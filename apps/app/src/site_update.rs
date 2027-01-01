// SPDX-FileCopyrightText: 2026 Axolotl Team
// SPDX-License-Identifier: GPL-3.0-only

//! In-launcher updates backed by the public site release archives.
//!
//! Windows, Linux and AppImage installs download the archive for their own
//! platform, verify its layout, and start a detached helper that waits for this
//! process to exit before replacing the installed app and launching it again.
//! Launcher settings and game data live outside the install directories and are
//! never touched by this flow.

use serde::Serialize;
use tauri::{AppHandle, State};

const WINDOWS_RELEASE_URL: &str =
    "https://simplemcserver.com/api/download/launcher/windows/release";
#[cfg(target_os = "linux")]
const LINUX_RELEASE_URL: &str =
    "https://simplemcserver.com/api/download/launcher/linux/release";

/// What the running installation can update and the system it was detected on.
///
/// The frontend uses `supported` to decide whether the in-app update action is
/// offered. The remaining fields let the launcher identify the distribution and
/// the package format without asking the user.
#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct SiteUpdateTarget {
    pub supported: bool,
    pub platform: String,
    pub system_name: String,
    pub system_version: String,
    pub package_type: Option<String>,
    pub reason: Option<String>,
}

#[tauri::command]
pub fn get_site_update_target(
    method: State<'_, crate::UpdateMethod>,
) -> Result<SiteUpdateTarget, String> {
    Ok(site_update_target_for(*method))
}

fn site_update_target_for(method: crate::UpdateMethod) -> SiteUpdateTarget {
    #[cfg(windows)]
    {
        let _ = method;
        SiteUpdateTarget {
            supported: true,
            platform: "windows".to_string(),
            system_name: "Windows".to_string(),
            system_version: tauri_plugin_os::version().to_string(),
            package_type: Some("zip".to_string()),
            reason: None,
        }
    }

    #[cfg(target_os = "linux")]
    {
        site_update_target_linux(method)
    }

    #[cfg(not(any(windows, target_os = "linux")))]
    {
        let _ = method;
        SiteUpdateTarget {
            supported: false,
            platform: std::env::consts::OS.to_string(),
            system_name: std::env::consts::OS.to_string(),
            system_version: tauri_plugin_os::version().to_string(),
            package_type: None,
            reason: Some(
                "In-launcher automatic updates are available on Windows and Linux."
                    .to_string(),
            ),
        }
    }
}

#[cfg(target_os = "linux")]
fn site_update_target_linux(method: crate::UpdateMethod) -> SiteUpdateTarget {
    let (system_name, system_version) = linux_system_identity();
    let in_appimage = appimage_path().is_some();

    #[cfg(feature = "updater")]
    let package_type = if in_appimage {
        Some("appimage")
    } else {
        match method {
            crate::UpdateMethod::Apt => Some("deb"),
            crate::UpdateMethod::Rpm => Some("rpm"),
            crate::UpdateMethod::Updater | crate::UpdateMethod::Manual => None,
        }
    };

    // The site installer for package formats depends on the updater feature's
    // package-manager integration. AppImage runs do not need it.
    #[cfg(not(feature = "updater"))]
    let package_type = {
        let _ = method;
        if in_appimage { Some("appimage") } else { None }
    };

    SiteUpdateTarget {
        supported: package_type.is_some(),
        platform: "linux".to_string(),
        system_name,
        system_version,
        package_type: package_type.map(str::to_string),
        reason: package_type.is_none().then(|| {
            "This Linux installation cannot update itself automatically. Install the official .deb, .rpm, or AppImage package, or update it from the download page."
                .to_string()
        }),
    }
}

#[tauri::command]
pub async fn install_site_update(
    app: AppHandle,
    version: String,
    method: State<'_, crate::UpdateMethod>,
) -> Result<(), String> {
    #[cfg(windows)]
    {
        let _ = method;
        windows_impl(app, version).await
    }

    #[cfg(target_os = "linux")]
    {
        linux_impl(app, version, *method).await
    }

    #[cfg(not(any(windows, target_os = "linux")))]
    {
        let _ = (app, version, method);
        Err(
            "In-launcher automatic updates are only available on Windows and Linux."
                .to_string(),
        )
    }
}

#[cfg(windows)]
async fn windows_impl(app: AppHandle, version: String) -> Result<(), String> {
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
        while let Some(chunk) =
            response.chunk().await.map_err(|error| error.to_string())?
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
        file.flush().await.map_err(|error| error.to_string())?;
        drop(file);

        validate_windows_release_archive(&zip_path)?;

        let executable =
            std::env::current_exe().map_err(|error| error.to_string())?;
        let install_dir = executable
            .parent()
            .ok_or_else(|| {
                "Current executable has no parent directory.".to_string()
            })?
            .to_path_buf();
        let updated_executable = install_dir.join("StrawberryLauncher.exe");
        let script = build_windows_helper_script(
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

#[cfg(target_os = "linux")]
async fn linux_impl(
    app: AppHandle,
    version: String,
    method: crate::UpdateMethod,
) -> Result<(), String> {
    use theseus::{
        LoadingBarType, emit_loading, init_loading, launcher_user_agent,
    };
    use tokio::io::AsyncWriteExt;

    let target = site_update_target_linux(method);
    if !target.supported {
        return Err(target.reason.clone().unwrap_or_else(|| {
            "This Linux installation cannot update itself automatically."
                .to_string()
        }));
    }
    let package_type = target.package_type.clone().ok_or_else(|| {
        "Could not determine the Linux update package format.".to_string()
    })?;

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

    let update_id = uuid::Uuid::new_v4();
    let temp_dir = std::env::temp_dir()
        .join(format!("strawberry-launcher-update-{update_id}"));
    let script_path = std::env::temp_dir()
        .join(format!("strawberry-launcher-update-{update_id}.sh"));
    tokio::fs::create_dir_all(&temp_dir)
        .await
        .map_err(|error| error.to_string())?;
    let archive_path = temp_dir.join("StrawberryLauncher-linux.zip");

    let result = async {
        let client = theseus::http_client_builder()
            .user_agent(launcher_user_agent())
            .build()
            .map_err(|error| error.to_string())?;
        let mut response = client
            .get(LINUX_RELEASE_URL)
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
        let mut file = tokio::fs::File::create(&archive_path)
            .await
            .map_err(|error| error.to_string())?;
        let mut downloaded = 0_u64;
        let mut reported = 0.0_f64;
        while let Some(chunk) =
            response.chunk().await.map_err(|error| error.to_string())?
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
        file.flush().await.map_err(|error| error.to_string())?;
        drop(file);

        if package_type == "appimage" {
            let executable = appimage_path().ok_or_else(|| {
                "Could not determine the current AppImage path.".to_string()
            })?;
            let file_name = executable
                .file_name()
                .ok_or_else(|| "AppImage path has no file name.".to_string())?;
            let staging = executable.with_file_name(format!(
                ".{}.update-{update_id}",
                file_name.to_string_lossy()
            ));
            let archive_for_extract = archive_path.clone();
            let kind_for_extract = package_type.clone();
            let staging_for_extract = staging.clone();
            tokio::task::spawn_blocking(move || {
                extract_linux_archive(
                    &archive_for_extract,
                    &kind_for_extract,
                    &staging_for_extract,
                )
            })
            .await
            .map_err(|error| {
                format!("Could not extract the update archive: {error}")
            })??;
            set_appimage_permissions(&staging)?;

            let script = build_appimage_update_script(
                std::process::id(),
                &temp_dir,
                &staging,
                &executable,
            );
            tokio::fs::write(&script_path, script.as_bytes())
                .await
                .map_err(|error| error.to_string())?;
            spawn_linux_helper(&script_path)?;
            let _ = emit_loading(
                &progress,
                (1.0 - reported).max(0.0),
                Some("Installing update..."),
            );
            return Ok(());
        }

        #[cfg(feature = "updater")]
        {
            let package_path = temp_dir.join(format!("update.{package_type}"));
            let archive_for_extract = archive_path.clone();
            let kind_for_extract = package_type.clone();
            let package_for_extract = package_path.clone();
            tokio::task::spawn_blocking(move || {
                extract_linux_archive(
                    &archive_for_extract,
                    &kind_for_extract,
                    &package_for_extract,
                )
            })
            .await
            .map_err(|error| {
                format!("Could not extract the update archive: {error}")
            })??;
            let data = tokio::fs::read(&package_path)
                .await
                .map_err(|error| error.to_string())?;
            let installer = method.package_installer().ok_or_else(|| {
                "This Linux installation has no supported package manager."
                    .to_string()
            })?;
            crate::install_linux_package(installer, data)
                .await
                .map_err(|error| error.to_string())?;

            let executable =
                std::env::current_exe().map_err(|error| error.to_string())?;
            let script = build_package_relaunch_script(
                std::process::id(),
                &temp_dir,
                &executable,
            );
            tokio::fs::write(&script_path, script.as_bytes())
                .await
                .map_err(|error| error.to_string())?;
            spawn_linux_helper(&script_path)?;
            let _ = emit_loading(
                &progress,
                (1.0 - reported).max(0.0),
                Some("Installing update..."),
            );
            Ok(())
        }

        #[cfg(not(feature = "updater"))]
        {
            let _ = (method, &archive_path, &package_type);
            Err("This build cannot install Linux packages automatically."
                .to_string())
        }
    }
    .await;

    if result.is_err() {
        let _ = tokio::fs::remove_dir_all(&temp_dir).await;
        let _ = tokio::fs::remove_file(&script_path).await;
    }
    result
}

#[cfg(target_os = "linux")]
fn appimage_path() -> Option<std::path::PathBuf> {
    use std::path::PathBuf;

    let path = PathBuf::from(std::env::var_os("APPIMAGE")?);
    if path.as_os_str().is_empty() || !path.is_file() {
        return None;
    }
    std::fs::canonicalize(&path).ok().or(Some(path))
}

#[cfg(target_os = "linux")]
fn set_appimage_permissions(path: &std::path::Path) -> Result<(), String> {
    use std::os::unix::fs::PermissionsExt;

    let mut permissions = std::fs::metadata(path)
        .map_err(|error| error.to_string())?
        .permissions();
    permissions.set_mode(0o755);
    std::fs::set_permissions(path, permissions)
        .map_err(|error| error.to_string())
}

#[cfg(target_os = "linux")]
fn spawn_linux_helper(script: &std::path::Path) -> Result<(), String> {
    use std::os::unix::process::CommandExt;
    use std::process::{Command, Stdio};

    let mut command = Command::new("/bin/sh");
    command
        .arg(script)
        .stdin(Stdio::null())
        .stdout(Stdio::null())
        .stderr(Stdio::null());
    command.process_group(0);
    command
        .spawn()
        .map(|_| ())
        .map_err(|error| format!("Could not start the update helper: {error}"))
}

#[cfg(target_os = "linux")]
fn shell_quote(path: &std::path::Path) -> String {
    format!("'{}'", path.to_string_lossy().replace('\'', "'\\''"))
}

#[cfg(target_os = "linux")]
fn build_package_relaunch_script(
    pid: u32,
    update_dir: &std::path::Path,
    executable: &std::path::Path,
) -> String {
    format!(
        r#"#!/bin/sh
pid={pid}
i=0
while kill -0 "$pid" 2>/dev/null; do
    i=$((i + 1))
    if [ "$i" -ge 2400 ]; then
        rm -rf {dir}
        exit 0
    fi
    sleep 0.25
done
sleep 0.5
rm -rf {dir}
exec {executable}
"#,
        pid = pid,
        dir = shell_quote(update_dir),
        executable = shell_quote(executable),
    )
}

#[cfg(target_os = "linux")]
fn build_appimage_update_script(
    pid: u32,
    update_dir: &std::path::Path,
    staging: &std::path::Path,
    executable: &std::path::Path,
) -> String {
    format!(
        r#"#!/bin/sh
pid={pid}
i=0
while kill -0 "$pid" 2>/dev/null; do
    i=$((i + 1))
    if [ "$i" -ge 2400 ]; then
        rm -rf {dir}
        rm -f {staging}
        exit 0
    fi
    sleep 0.25
done
sleep 0.5
mv -f {staging} {executable}
chmod +x {executable}
rm -rf {dir}
exec {executable}
"#,
        pid = pid,
        dir = shell_quote(update_dir),
        staging = shell_quote(staging),
        executable = shell_quote(executable),
    )
}

#[cfg(target_os = "linux")]
fn extract_linux_archive(
    archive_path: &std::path::Path,
    package_type: &str,
    destination: &std::path::Path,
) -> Result<(), String> {
    use std::io::{Read, Write};

    let extension = match package_type {
        "deb" => ".deb",
        "rpm" => ".rpm",
        "appimage" => ".appimage",
        _ => {
            return Err(format!(
                "Unsupported Linux update package type: {package_type}"
            ));
        }
    };
    let file =
        std::fs::File::open(archive_path).map_err(|error| error.to_string())?;
    let mut archive =
        zip::ZipArchive::new(file).map_err(|error| error.to_string())?;
    let mut selected = None;

    for index in 0..archive.len() {
        let entry =
            archive.by_index(index).map_err(|error| error.to_string())?;
        let name = entry.name().map_err(|error| error.to_string())?.to_string();
        if !is_safe_linux_archive_name(&name) {
            return Err(format!(
                "The Linux update archive contains an unexpected path: {name}"
            ));
        }
        if name.to_ascii_lowercase().ends_with(extension) {
            if selected.is_some() {
                return Err(
                    "The Linux update archive contains more than one matching package."
                        .to_string(),
                );
            }
            selected = Some(name);
        }
    }

    let selected = selected.ok_or_else(|| {
        format!(
            "The Linux update archive does not contain a {} package.",
            package_type
        )
    })?;
    let mut entry = archive
        .by_name(&selected)
        .map_err(|error| error.to_string())?;
    let mut output = std::fs::File::create(destination)
        .map_err(|error| error.to_string())?;
    let mut buffer = [0_u8; 64 * 1024];
    loop {
        let read =
            entry.read(&mut buffer).map_err(|error| error.to_string())?;
        if read == 0 {
            break;
        }
        output
            .write_all(&buffer[..read])
            .map_err(|error| error.to_string())?;
    }
    output.flush().map_err(|error| error.to_string())?;
    Ok(())
}

fn is_safe_linux_archive_name(name: &str) -> bool {
    if name.is_empty()
        || name.contains('/')
        || name.contains('\\')
        || name == "."
        || name == ".."
    {
        return false;
    }
    let lower = name.to_ascii_lowercase();
    lower.ends_with(".deb")
        || lower.ends_with(".rpm")
        || lower.ends_with(".appimage")
        || lower == "readme.txt"
        || lower == "license.txt"
}

fn parse_linux_os_release(content: &str) -> (Option<String>, Option<String>) {
    let mut name = None;
    let mut version_id = None;
    let mut version = None;
    for line in content.lines() {
        let line = line.trim();
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let Some((key, value)) = line.split_once('=') else {
            continue;
        };
        let value = value.trim();
        let value = value
            .strip_prefix('"')
            .and_then(|value| value.strip_suffix('"'))
            .or_else(|| {
                value
                    .strip_prefix('\'')
                    .and_then(|value| value.strip_suffix('\''))
            })
            .unwrap_or(value)
            .replace("\\\"", "\"");
        match key {
            "NAME" if name.is_none() => name = Some(value),
            "VERSION_ID" if version_id.is_none() => version_id = Some(value),
            "VERSION" if version.is_none() => version = Some(value),
            _ => {}
        }
    }
    (name, version_id.or(version))
}

#[cfg(target_os = "linux")]
fn linux_system_identity() -> (String, String) {
    let content = std::fs::read_to_string("/etc/os-release")
        .or_else(|_| std::fs::read_to_string("/usr/lib/os-release"))
        .unwrap_or_default();
    let (name, version) = parse_linux_os_release(&content);
    (
        name.unwrap_or_else(|| "Linux".to_string()),
        version.unwrap_or_else(|| tauri_plugin_os::version().to_string()),
    )
}

#[cfg(windows)]
fn validate_windows_release_archive(
    path: &std::path::Path,
) -> Result<(), String> {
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
fn build_windows_helper_script(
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

#[cfg(test)]
mod tests {
    use super::*;

    #[cfg(windows)]
    #[test]
    fn windows_uses_the_site_zip_archive() {
        let target = site_update_target_for(crate::UpdateMethod::Updater);
        assert!(target.supported);
        assert_eq!(target.platform, "windows");
        assert_eq!(target.package_type.as_deref(), Some("zip"));
    }

    #[test]
    fn parses_distribution_identity_from_os_release() {
        assert_eq!(
            parse_linux_os_release(
                "NAME=\"Ubuntu\"\nVERSION=\"24.04.3 LTS\"\nVERSION_ID=\"24.04\"\n"
            ),
            (Some("Ubuntu".to_string()), Some("24.04".to_string()))
        );
        assert_eq!(
            parse_linux_os_release(
                "# a comment\nNAME='Fedora Linux'\nVERSION_ID=42\n"
            ),
            (Some("Fedora Linux".to_string()), Some("42".to_string()))
        );
    }

    #[test]
    fn accepts_only_flat_linux_package_archives() {
        for name in [
            "StrawberryLauncher.deb",
            "StrawberryLauncher.rpm",
            "StrawberryLauncher-x86_64.AppImage",
            "README.txt",
        ] {
            assert!(is_safe_linux_archive_name(name), "{name}");
        }
        for name in [
            "",
            "../StrawberryLauncher.deb",
            "linux/StrawberryLauncher.deb",
            "linux\\StrawberryLauncher.deb",
            "pkg.tar.zst",
        ] {
            assert!(!is_safe_linux_archive_name(name), "{name}");
        }
    }
}
