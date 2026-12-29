// SPDX-FileCopyrightText: 2026 Axolotl Team
// SPDX-License-Identifier: GPL-3.0-only

//! In-launcher Windows updates backed by the public site release archive.
//!
//! The app downloads the portable archive, verifies its layout, and starts a
//! detached PowerShell helper. The helper waits for this process to exit, then
//! replaces the executable/resources in place and launches the updated app.
//! Launcher settings and game data live outside the install directory and are
//! never touched by this flow.

use tauri::AppHandle;

const WINDOWS_RELEASE_URL: &str =
    "https://simplemcserver.com/api/download/launcher/windows/release";

#[tauri::command]
pub async fn install_site_update(
    app: AppHandle,
    version: String,
) -> Result<(), String> {
    #[cfg(windows)]
    {
        windows_impl(app, version).await
    }
    #[cfg(not(windows))]
    {
        let _ = (app, version);
        Err(
            "In-launcher automatic updates are only available on Windows."
                .to_string(),
        )
    }
}

#[cfg(windows)]
async fn windows_impl(
    app: AppHandle,
    version: String,
) -> Result<(), String> {
    use std::os::windows::process::CommandExt;
    use std::process::{Command, Stdio};
    use theseus::{
        LoadingBarType, emit_loading, init_loading, launcher_user_agent,
    };
    use tokio::io::AsyncWriteExt;

    const CREATE_NO_WINDOW: u32 = 0x0800_0000;

    let current_version = app.package_info().version.to_string();
    let progress = init_loading(
        LoadingBarType::LauncherUpdate {
            version: version.clone(),
            current_version,
        },
        1.0,
        "Downloading update...",
    )
    .await
    .map_err(|error| error.to_string())?;

    let temp_dir = std::env::temp_dir().join(format!(
        "strawberry-launcher-update-{}",
        uuid::Uuid::new_v4()
    ));
    tokio::fs::create_dir_all(&temp_dir)
        .await
        .map_err(|error| error.to_string())?;
    let zip_path = temp_dir.join("StrawberryLauncher.zip");
    let script_path = temp_dir.join("install-update.ps1");

    let result = async {
        let client = theseus::http_client_builder()
            .user_agent(launcher_user_agent())
            .build()
            .map_err(|error| error.to_string())?;
        let mut response = client
            .get(WINDOWS_RELEASE_URL)
            .send()
            .await
            .map_err(|error| error.to_string())?;
        if !response.status().is_success() {
            return Err(format!(
                "Update download failed with HTTP {}.",
                response.status()
            ));
        }
        let total = response.content_length();
        let mut file = tokio::fs::File::create(&zip_path)
            .await
            .map_err(|error| error.to_string())?;
        let mut downloaded = 0_u64;
        let mut reported = 0.0_f64;
        while let Some(chunk) = response
            .chunk()
            .await
            .map_err(|error| error.to_string())?
        {
            file.write_all(&chunk)
                .await
                .map_err(|error| error.to_string())?;
            downloaded += chunk.len() as u64;
            if let Some(total) = total
                && total > 0
            {
                let fraction =
                    (downloaded as f64 / total as f64).clamp(0.0, 1.0) * 0.95;
                let increment = (fraction - reported).max(0.0);
                reported += increment;
                let _ = emit_loading(
                    &progress,
                    increment,
                    Some("Downloading update..."),
                );
            }
        }
        file.flush()
            .await
            .map_err(|error| error.to_string())?;
        drop(file);

        validate_release_archive(&zip_path)?;

        let executable = std::env::current_exe()
            .map_err(|error| error.to_string())?;
        let install_dir = executable
            .parent()
            .ok_or_else(|| {
                "Current executable has no parent directory.".to_string()
            })?
            .to_path_buf();
        let updated_executable = install_dir.join("StrawberryLauncher.exe");
        let script = build_helper_script(
            std::process::id(),
            &install_dir,
            &updated_executable,
            &zip_path,
            &temp_dir.join("update.log"),
            &temp_dir,
        );
        let mut script_bytes = vec![0xEF_u8, 0xBB_u8, 0xBF_u8];
        script_bytes.extend_from_slice(script.as_bytes());
        tokio::fs::write(&script_path, script_bytes)
            .await
            .map_err(|error| error.to_string())?;

        let mut command = Command::new("powershell.exe");
        command.args([
            "-NoProfile",
            "-NonInteractive",
            "-ExecutionPolicy",
            "Bypass",
            "-File",
            script_path.as_os_str().to_string_lossy().as_ref(),
        ]);
        command
            .stdin(Stdio::null())
            .stdout(Stdio::null())
            .stderr(Stdio::null())
            .creation_flags(CREATE_NO_WINDOW);
        command.spawn().map_err(|error| {
            format!("Could not start the update helper: {error}")
        })?;

        let _ = emit_loading(
            &progress,
            (1.0 - reported).max(0.0),
            Some("Installing update..."),
        );
        Ok(())
    }
    .await;

    if result.is_err() {
        let _ = tokio::fs::remove_dir_all(&temp_dir).await;
    }
    result
}

#[cfg(windows)]
fn validate_release_archive(path: &std::path::Path) -> Result<(), String> {
    let file = std::fs::File::open(path).map_err(|error| error.to_string())?;
    let archive =
        zip::ZipArchive::new(file).map_err(|error| error.to_string())?;
    let mut has_executable = false;
    for name in archive.file_names() {
        let name = name.map_err(|error| error.to_string())?;
        if name == "StrawberryLauncher.exe" {
            has_executable = true;
        }
        let allowed = name == "StrawberryLauncher.exe"
            || name == "LICENSE.txt"
            || name.starts_with("resources/")
            || name.starts_with("licenses/");
        let safe = !name.starts_with('/')
            && !name.contains('\\')
            && !name
                .split('/')
                .any(|component| component == ".." || component == ".");
        if !allowed || !safe {
            return Err(format!(
                "The update archive contains an unexpected path: {name}"
            ));
        }
    }
    if !has_executable {
        return Err(
            "The update archive does not contain StrawberryLauncher.exe."
                .to_string(),
        );
    }
    Ok(())
}

#[cfg(windows)]
fn powershell_quote(value: &std::path::Path) -> String {
    format!("'{}'", value.to_string_lossy().replace('\'', "''"))
}

#[cfg(windows)]
fn build_helper_script(
    pid: u32,
    install_dir: &std::path::Path,
    executable: &std::path::Path,
    zip: &std::path::Path,
    log: &std::path::Path,
    temp_dir: &std::path::Path,
) -> String {
    format!(
        r#"$ErrorActionPreference = 'Stop'
$pidToWait = {pid}
$installDir = {install_dir}
$exe = {executable}
$zip = {zip}
$log = {log}
$tempDir = {temp_dir}
$deadline = (Get-Date).AddMinutes(10)
while ((Get-Process -Id $pidToWait -ErrorAction SilentlyContinue) -and ((Get-Date) -lt $deadline)) {{
    Start-Sleep -Milliseconds 250
}}
if (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue) {{
    exit 0
}}
Start-Sleep -Milliseconds 1000
try {{
    Expand-Archive -LiteralPath $zip -DestinationPath $installDir -Force
    Start-Process -FilePath $exe -WorkingDirectory $installDir
}} catch {{
    try {{ $_ | Out-String | Out-File -LiteralPath $log -Encoding UTF8 }} catch {{}}
    try {{ Start-Process -FilePath $exe -WorkingDirectory $installDir }} catch {{}}
}} finally {{
    try {{ Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue }} catch {{}}
}}
"#,
        pid = pid,
        install_dir = powershell_quote(install_dir),
        executable = powershell_quote(executable),
        zip = powershell_quote(zip),
        log = powershell_quote(log),
        temp_dir = powershell_quote(temp_dir),
    )
}
