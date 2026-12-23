; Instalator Breezy Browser (Inno Setup 6)
#define MyAppName "Breezy Browser"
; Wersję podaje workflow (/DMyAppVersion=...) z WindBrowser.csproj; ta wartość działa przy ręcznym budowaniu
#ifndef MyAppVersion
#define MyAppVersion "1.1.4"
#endif
#define MyAppExe "BreezyBrowser.exe"
[Setup]
AppId={{7E3C9A41-2B6D-4F08-8C15-A9D4E6B20F37}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=Breezy
DefaultDirName={autopf}\Breezy Browser
DefaultGroupName=Breezy Browser
DisableProgramGroupPage=yes
OutputDir=dist
OutputBaseFilename=BreezyBrowser-Setup-{#MyAppVersion}
SetupIconFile=wind.ico
UninstallDisplayIcon={app}\{#MyAppExe}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
; Instalacja zawsze dla bieżącego użytkownika: aktualizacja z poziomu programu trafia wtedy w to samo miejsce (bez dubli)
[Languages]
; Polski tylko jeśli ta wersja Inno Setup ma plik tłumaczenia (inaczej build by się wywalił)
#if FileExists(CompilerPath + "Languages\Polish.isl")
Name: "polish"; MessagesFile: "compiler:Languages\Polish.isl"
#endif
Name: "english"; MessagesFile: "compiler:Default.isl"
[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
[Files]
Source: "publish\{#MyAppExe}"; DestDir: "{app}"; Flags: ignoreversion
[Icons]
Name: "{autoprograms}\Breezy Browser"; Filename: "{app}\{#MyAppExe}"; IconFilename: "{app}\{#MyAppExe}"
Name: "{autodesktop}\Breezy Browser"; Filename: "{app}\{#MyAppExe}"; IconFilename: "{app}\{#MyAppExe}"; Tasks: desktopicon
[InstallDelete]
; Skróty ze starej nazwy programu (Wind Browser) znikają przy instalacji lub aktualizacji
Type: files; Name: "{autodesktop}\Wind Browser.lnk"
Type: files; Name: "{autoprograms}\Wind Browser.lnk"
Type: files; Name: "{userdesktop}\Wind Browser.lnk"
Type: files; Name: "{userprograms}\Wind Browser.lnk"
[Run]
Filename: "{app}\{#MyAppExe}"; Description: "{cm:LaunchProgram,Breezy Browser}"; Flags: nowait postinstall skipifsilent
