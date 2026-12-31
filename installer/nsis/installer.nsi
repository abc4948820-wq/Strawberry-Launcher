; Strawberry Launcher — NSIS 3.x (Unicode) graphical installer (Modern UI 2)
; Mirrors the DeepSeek Harness desktop installer flow:
; welcome -> install directory -> progress -> finish (with Run).
;
; Build with:
;   "C:\Program Files (x86)\NSIS\Bin\makensis.exe" installer.nsi

Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "nsDialogs.nsh"

!define APP_NAME "Strawberry Launcher"
!define APP_VERSION "1.13.1"
!define APP_ID "com.simplemcserver.strawberrylauncher"
!define APP_EXE "StrawberryLauncher.exe"
!define APP_UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\StrawberryLauncher"

; The app body is downloaded during setup and is intentionally never shown in the UI.
!ifndef BODY_URL
  !define BODY_URL "https://simplemcserver.com/api/download/launcher/windows/release"
!endif

; PowerShell (base64 UTF-16LE) that removes this launcher's saved entries from
; Windows Credential Manager after the user enables "完全清理".
!define CREDENTIAL_CLEANUP_PS "JABtACAAPQAgACcAYwBvAG0ALgBzAGkAbQBwAGwAZQBtAGMAcwBlAHIAdgBlAHIALgBzAHQAcgBhAHcAYgBlAHIAcgB5AGwAYQB1AG4AYwBoAGUAcgAnAAoAYwBtAGQAawBlAHkALgBlAHgAZQAgAC8AbABpAHMAdAAgADIAPgAkAG4AdQBsAGwAIAB8ACAAVwBoAGUAcgBlAC0ATwBiAGoAZQBjAHQAIAB7ACAAJABfACAALQBtAGEAdABjAGgAIAAiAHQAYQByAGcAZQB0AD0AKAAuACsAJABtACkAXABzACoAJAAiACAAfQAgAHwAIABGAG8AcgBFAGEAYwBoAC0ATwBiAGoAZQBjAHQAIAB7ACAAJgAgAGMAbQBkAGsAZQB5AC4AZQB4AGUAIAAiAC8AZABlAGwAZQB0AGUAOgAkACgAJABNAGEAdABjAGgAZQBzAFsAMQBdACkAIgAgAHwAIABPAHUAdAAtAE4AdQBsAGwAIAB9AA=="

Name "${APP_NAME} ${APP_VERSION}"
OutFile "StrawberryLauncherSetup.exe"
InstallDir "$PROFILE\StrawberryLauncher"
InstallDirRegKey HKCU "Software\StrawberryLauncher" "InstallDir"
RequestExecutionLevel user
SetCompressor /SOLID lzma

!define MUI_ICON "..\..\apps\app\icons\icon.ico"
!define MUI_UNICON "..\..\apps\app\icons\icon.ico"

!define MUI_WELCOMEPAGE_TITLE "欢迎使用 Strawberry Launcher 安装向导"
!define MUI_WELCOMEPAGE_TEXT "本向导将引导您完成 Strawberry Launcher 的安装。$\r$\n$\r$\n点击「下一步」继续。"
!define MUI_FINISHPAGE_TITLE "安装完成"
!define MUI_FINISHPAGE_TEXT "Strawberry Launcher 已成功安装到您的计算机。$\r$\n$\r$\n点击「完成」退出安装向导。"
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "运行 Strawberry Launcher"
!define MUI_UNCONFIRMPAGE_TEXT_TOP "卸载 Strawberry Launcher。下一步可选择是否同时清理设置和登录数据；用户存档、游戏数据和备份始终保留。"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
UninstPage custom un.CleanupOptionsShow un.CleanupOptionsLeave
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "SimpChinese"

VIProductVersion "1.13.1.0"
VIAddVersionKey "ProductName" "Strawberry Launcher"
VIAddVersionKey "ProductVersion" "1.13.1"
VIAddVersionKey "FileDescription" "Strawberry Launcher 安装程序"
VIAddVersionKey "FileVersion" "1.13.1"
VIAddVersionKey "LegalCopyright" "GPL-3.0"

Function .onInit
  InitPluginsDir
FunctionEnd

Var UninstallFullCleanup
Var UninstallCleanupCheckbox

Function un.onInit
  StrCpy $UninstallFullCleanup "0"
FunctionEnd

Function un.CleanupOptionsShow
  !insertmacro MUI_HEADER_TEXT "卸载选项" "选择是否同时清理设置和登录数据"
  nsDialogs::Create 1018
  Pop $0
  ${If} $0 == error
    Abort
  ${EndIf}

  ${NSD_CreateCheckBox} 0 0u 100% 12u "完全清理：同时删除所有设置和登录数据"
  Pop $UninstallCleanupCheckbox
  ${NSD_CreateLabel} 0 18u 100% 26u "勾选后会清理设置、登录信息、缓存和保存的登录凭据，但不会删除用户存档。"
  Pop $0
  ${NSD_CreateLabel} 0 48u 100% 26u "不勾选则只删除启动器本体、快捷方式、文件关联和卸载信息，保留所有设置与登录数据。"
  Pop $0
  ${NSD_CreateLabel} 0 78u 100% 26u "无论选择哪一项，用户存档、游戏实例和备份都不会被删除。"
  Pop $0

  nsDialogs::Show
FunctionEnd

Function un.CleanupOptionsLeave
  ${NSD_GetState} $UninstallCleanupCheckbox $UninstallFullCleanup
FunctionEnd

Section "Main" SecMain
  InitPluginsDir
  CreateDirectory "$INSTDIR"
  SetOutPath "$INSTDIR"

  ; Download the latest Windows build ZIP. /POPUP with an alias hides the real URL.
  inetc::get /POPUP "Strawberry Launcher 官方下载" /CAPTION "正在下载 Strawberry Launcher" \
    /CONNECTTIMEOUT 30 /RECEIVETIMEOUT 120 \
    "${BODY_URL}" "$PLUGINSDIR\StrawberryLauncher.zip" /END
  Pop $0
  StrCmp $0 "OK" download_ok
    DetailPrint "Download failed: $0"
    MessageBox MB_OK|MB_ICONSTOP "无法下载 Strawberry Launcher，请检查网络连接后重试。" /SD IDOK
    Abort
  download_ok:

  DetailPrint "正在解压 Strawberry Launcher..."
  nsisunz::UnzipToLog /text "解压: %f" "$PLUGINSDIR\StrawberryLauncher.zip" "$INSTDIR"
  Pop $0
  StrCmp $0 "success" extract_ok
    DetailPrint "Extract failed: $0"
    MessageBox MB_OK|MB_ICONSTOP "解压 Strawberry Launcher 失败，请重试。" /SD IDOK
    Abort
  extract_ok:
  Delete "$PLUGINSDIR\StrawberryLauncher.zip"

  WriteUninstaller "$INSTDIR\Uninstall.exe"

  CreateShortcut "$DESKTOP\Strawberry Launcher.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0
  CreateDirectory "$SMPROGRAMS\Strawberry Launcher"
  CreateShortcut "$SMPROGRAMS\Strawberry Launcher\Strawberry Launcher.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0

  WriteRegStr HKCU "${APP_UNINSTALL_KEY}" "DisplayName" "${APP_NAME}"
  WriteRegStr HKCU "${APP_UNINSTALL_KEY}" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKCU "${APP_UNINSTALL_KEY}" "Publisher" "simplemcserver"
  WriteRegStr HKCU "${APP_UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${APP_UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\${APP_EXE},0"
  WriteRegStr HKCU "${APP_UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${APP_UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegStr HKCU "${APP_UNINSTALL_KEY}" "URLInfoAbout" "https://simplemcserver.com/"
  WriteRegDWORD HKCU "${APP_UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${APP_UNINSTALL_KEY}" "NoRepair" 1

  WriteRegStr HKCU "Software\StrawberryLauncher" "InstallDir" "$INSTDIR"

  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\App Paths\${APP_EXE}" "" "$INSTDIR\${APP_EXE}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\App Paths\${APP_EXE}" "Path" "$INSTDIR"

  WriteRegStr HKCU "Software\Classes\strawberry" "" "URL:Strawberry Launcher Protocol"
  WriteRegStr HKCU "Software\Classes\strawberry" "URL Protocol" ""
  WriteRegStr HKCU "Software\Classes\strawberry\DefaultIcon" "" "$INSTDIR\${APP_EXE},0"
  WriteRegStr HKCU "Software\Classes\strawberry\shell\open\command" "" '"$INSTDIR\${APP_EXE}" "%1"'

  WriteRegStr HKCU "Software\Classes\.mrpack" "" "StrawberryLauncher.mrpack"
  WriteRegStr HKCU "Software\Classes\StrawberryLauncher.mrpack" "" "Strawberry Launcher Modpack"
  WriteRegStr HKCU "Software\Classes\StrawberryLauncher.mrpack\DefaultIcon" "" "$INSTDIR\${APP_EXE},0"
  WriteRegStr HKCU "Software\Classes\StrawberryLauncher.mrpack\shell\open\command" "" '"$INSTDIR\${APP_EXE}" "%1"'

  WriteRegStr HKCU "Software\Classes\.schem" "" "StrawberryLauncher.schematic"
  WriteRegStr HKCU "Software\Classes\.schematic" "" "StrawberryLauncher.schematic"
  WriteRegStr HKCU "Software\Classes\.litematic" "" "StrawberryLauncher.schematic"
  WriteRegStr HKCU "Software\Classes\StrawberryLauncher.schematic" "" "Strawberry Launcher Schematic"
  WriteRegStr HKCU "Software\Classes\StrawberryLauncher.schematic\DefaultIcon" "" "$INSTDIR\${APP_EXE},0"
  WriteRegStr HKCU "Software\Classes\StrawberryLauncher.schematic\shell\open\command" "" '"$INSTDIR\${APP_EXE}" "%1"'

  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, i 0, i 0)'

  ; Start the newly installed launcher after the finish page if requested.
  WriteRegStr HKCU "Software\StrawberryLauncher" "LastInstallVersion" "${APP_VERSION}"
SectionEnd

Section "Uninstall"
  ; Stop the launcher before deleting its files.
  nsExec::ExecToLog 'taskkill /F /IM StrawberryLauncher.exe'
  Pop $0
  Sleep 500

  Delete "$DESKTOP\Strawberry Launcher.lnk"
  Delete "$SMPROGRAMS\Strawberry Launcher\Strawberry Launcher.lnk"
  RMDir "$SMPROGRAMS\Strawberry Launcher"

  ReadRegStr $0 HKCU "Software\Classes\.mrpack" ""
  ${If} $0 == "StrawberryLauncher.mrpack"
    DeleteRegValue HKCU "Software\Classes\.mrpack" ""
  ${EndIf}
  ReadRegStr $0 HKCU "Software\Classes\.schem" ""
  ${If} $0 == "StrawberryLauncher.schematic"
    DeleteRegValue HKCU "Software\Classes\.schem" ""
  ${EndIf}
  ReadRegStr $0 HKCU "Software\Classes\.schematic" ""
  ${If} $0 == "StrawberryLauncher.schematic"
    DeleteRegValue HKCU "Software\Classes\.schematic" ""
  ${EndIf}
  ReadRegStr $0 HKCU "Software\Classes\.litematic" ""
  ${If} $0 == "StrawberryLauncher.schematic"
    DeleteRegValue HKCU "Software\Classes\.litematic" ""
  ${EndIf}

  DeleteRegKey HKCU "${APP_UNINSTALL_KEY}"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\App Paths\${APP_EXE}"
  DeleteRegKey HKCU "Software\Classes\strawberry"
  DeleteRegKey HKCU "Software\Classes\StrawberryLauncher.mrpack"
  DeleteRegKey HKCU "Software\Classes\StrawberryLauncher.schematic"
  DeleteRegKey HKCU "Software\StrawberryLauncher"

  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, i 0, i 0)'

  ; "完全清理" is opt-in. Never remove %LOCALAPPDATA%\StrawberryLauncher:
  ; that directory can contain game instances and user saves.
  ${If} $UninstallFullCleanup == "1"
    RMDir /r "$APPDATA\com.simplemcserver.strawberrylauncher\cache"
    RMDir /r "$APPDATA\com.simplemcserver.strawberrylauncher\caches"
    RMDir /r "$APPDATA\com.simplemcserver.strawberrylauncher\data"
    RMDir /r "$APPDATA\com.simplemcserver.strawberrylauncher\launcher_logs"
    RMDir /r "$APPDATA\com.simplemcserver.strawberrylauncher\Backups\databases"
    RMDir /r "$APPDATA\com.simplemcserver.strawberrylauncher\Backups\app-db"
    Delete "$APPDATA\com.simplemcserver.strawberrylauncher\app-window-state.json"
    Delete "$APPDATA\com.simplemcserver.strawberrylauncher\native-download-reputation.json"
    RMDir /r "$LOCALAPPDATA\com.simplemcserver.strawberrylauncher"

    ; Remove saved login/credential entries from Windows Credential Manager.
    nsExec::ExecToLog 'powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand ${CREDENTIAL_CLEANUP_PS}'
    Pop $0

    ; Remove empty settings containers, but keep profiles/ and Backups/instances/.
    RMDir "$APPDATA\com.simplemcserver.strawberrylauncher\Backups"
    RMDir "$APPDATA\com.simplemcserver.strawberrylauncher"
  ${EndIf}

  Delete "$INSTDIR\Uninstall.exe"
  RMDir /r "$INSTDIR"
SectionEnd
