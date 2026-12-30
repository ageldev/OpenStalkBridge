; OpenStalk Bridge - Inno Setup 6 script
; Built by build.ps1:  ISCC.exe /DMyAppVersion=1.7.0 installer\OpenStalkBridge.iss
; Expects the published app in ..\dist (OpenStalkBridge.exe + plugin\).

#define MyAppName "OpenStalk Bridge"
#ifndef MyAppVersion
  #define MyAppVersion "1.7.0"
#endif
#define MyAppExe "OpenStalkBridge.exe"
; Chinese messages: from Inno Setup itself, or downloaded next to this script by the build
#define ChineseIsl FileExists(AddBackslash(SourcePath) + "ChineseSimplified.isl") ? AddBackslash(SourcePath) + "ChineseSimplified.isl" : (FileExists(AddBackslash(CompilerPath) + "Languages\ChineseSimplified.isl") ? "compiler:Languages\ChineseSimplified.isl" : "")
#define HaveChinese ChineseIsl != ""
; Korean messages: in Inno Setup 6.3+, else downloaded next to this script by the build
#define KoreanIsl FileExists(AddBackslash(SourcePath) + "Korean.isl") ? AddBackslash(SourcePath) + "Korean.isl" : (FileExists(AddBackslash(CompilerPath) + "Languages\Korean.isl") ? "compiler:Languages\Korean.isl" : "")
#define HaveKorean KoreanIsl != ""

[Setup]
AppId={{8C6E2B57-4C1D-4E8B-9A35-0B5F5E2C9A11}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher=OpenStalk Bridge contributors
DefaultDirName={localappdata}\Programs\OpenStalk Bridge
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist-installer
OutputBaseFilename=OpenStalkBridge-Setup-{#MyAppVersion}
SetupIconFile=..\app\app.ico
UninstallDisplayIcon={app}\{#MyAppExe}
UninstallDisplayName={#MyAppName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=yes
UsePreviousLanguage=no
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
CloseApplications=yes
RestartApplications=no
LicenseFile=license.txt

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"; LicenseFile: "license.txt"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"; LicenseFile: "license_tr.txt"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"; LicenseFile: "license_de.txt"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"; LicenseFile: "license_es.txt"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"; LicenseFile: "license_ru.txt"
#if HaveChinese
Name: "zh"; MessagesFile: "{#ChineseIsl}"; LicenseFile: "license_zh.txt"
#endif
#if HaveKorean
Name: "ko"; MessagesFile: "{#KoreanIsl}"; LicenseFile: "license_ko.txt"
#endif

[CustomMessages]
GroupStartup=Windows:
TaskAutostart=Start OpenStalk Bridge with Windows (hidden in the tray)
TaskDesktop=Create a desktop shortcut
tr.GroupStartup=Windows:
tr.TaskAutostart=Windows açılınca OpenStalk Bridge'i başlat (sistem tepsisinde gizli)
tr.TaskDesktop=Masaüstü kısayolu oluştur
de.GroupStartup=Windows:
de.TaskAutostart=OpenStalk Bridge mit Windows starten (versteckt im Infobereich)
de.TaskDesktop=Desktop-Verknüpfung erstellen
es.GroupStartup=Windows:
es.TaskAutostart=Iniciar OpenStalk Bridge con Windows (oculto en la bandeja)
es.TaskDesktop=Crear un acceso directo en el escritorio
ru.GroupStartup=Windows:
ru.TaskAutostart=Запускать OpenStalk Bridge вместе с Windows (скрыто в трее)
ru.TaskDesktop=Создать ярлык на рабочем столе
#if HaveKorean
ko.GroupStartup=Windows:
ko.TaskAutostart=Windows 시작 시 OpenStalk Bridge 실행 (트레이에 숨김)
ko.TaskDesktop=바탕 화면 바로 가기 만들기
#endif
#if HaveChinese
zh.GroupStartup=Windows:
zh.TaskAutostart=开机时启动 OpenStalk Bridge（隐藏在托盘中）
zh.TaskDesktop=创建桌面快捷方式
#endif

[Tasks]
Name: "autostart"; Description: "{cm:TaskAutostart}"; GroupDescription: "{cm:GroupStartup}"
Name: "desktopicon"; Description: "{cm:TaskDesktop}"; GroupDescription: "{cm:GroupStartup}"

[Files]
Source: "..\dist\{#MyAppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\plugin\*"; DestDir: "{app}\plugin"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\dist\README.md"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "COPYING.txt"; Flags: ignoreversion
Source: "license.txt"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "license_tr.txt"; DestDir: "{app}"; DestName: "LICENSE.tr.txt"; Flags: ignoreversion
Source: "license_de.txt"; DestDir: "{app}"; DestName: "LICENSE.de.txt"; Flags: ignoreversion
Source: "license_zh.txt"; DestDir: "{app}"; DestName: "LICENSE.zh.txt"; Flags: ignoreversion
Source: "license_es.txt"; DestDir: "{app}"; DestName: "LICENSE.es.txt"; Flags: ignoreversion
Source: "license_ru.txt"; DestDir: "{app}"; DestName: "LICENSE.ru.txt"; Flags: ignoreversion
Source: "license_ko.txt"; DestDir: "{app}"; DestName: "LICENSE.ko.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Tasks: desktopicon

[Registry]
; language chosen in Setup -> the app starts in that language
Root: HKCU; Subkey: "Software\OpenStalkBridge"; ValueType: string; ValueName: "Language"; ValueData: "{language}"; Flags: uninsdeletekey
; start with Windows (the app can switch this later in Settings)
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "OpenStalkBridge"; ValueData: """{app}\{#MyAppExe}"" --minimized"; Tasks: autostart; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[Code]
// The app can turn "start with Windows" on by itself, so always clean the Run value on uninstall.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'OpenStalkBridge');
end;

