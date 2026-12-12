; Instalator Wind Browser (Inno Setup 6)
#define MyAppName "Wind Browser"
#define MyAppVersion "1.0.1"
#define MyAppExe "WindBrowser.exe"

[Setup]
AppId={{B6D1A7E2-5C0F-4B9E-9A55-7D2F6C0E1A11}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=Wind
DefaultDirName={autopf}\Wind Browser
DefaultGroupName=Wind Browser
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=WindBrowser-Setup-{#MyAppVersion}
SetupIconFile=..\WindBrowser\Assets\wind.ico
UninstallDisplayIcon={app}\{#MyAppExe}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog

[Languages]
; Polski tylko jeśli ta wersja Inno Setup ma plik tłumaczenia (inaczej build by się wywalił)
#if FileExists(CompilerPath + "Languages\Polish.isl")
Name: "polish"; MessagesFile: "compiler:Languages\Polish.isl"
#endif
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\publish\{#MyAppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Wind Browser"; Filename: "{app}\{#MyAppExe}"
Name: "{autodesktop}\Wind Browser"; Filename: "{app}\{#MyAppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "{cm:LaunchProgram,Wind Browser}"; Flags: nowait postinstall skipifsilent
