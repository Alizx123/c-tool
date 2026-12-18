; C Tool installer: a classic wizard (language, license, folder, shortcuts).
; It installs the Velopack portable package, so the app keeps updating itself from GitHub Releases.
; Build: ISCC.exe /DAppVersion=2.2.0 /DSourceDir=<unzipped CToolApp-win-Portable.zip> installer\CTool.iss

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\portable"
#endif

[Setup]
; Never change AppId: Windows uses it to find the installed copy for upgrades and uninstall.
AppId={{6C1F3E2A-8B4D-4E7A-9C25-3F0D7A1B5E64}
AppName=C Tool
AppVersion={#AppVersion}
AppVerName=C Tool {#AppVersion}
AppPublisher=Alizx123
AppPublisherURL=https://github.com/Alizx123/c-tool
AppSupportURL=https://github.com/Alizx123/c-tool/issues
AppUpdatesURL=https://github.com/Alizx123/c-tool/releases
AppCopyright=Copyright (C) 2026 Alizx123
DefaultDirName={commonpf64}\C Tool
DefaultGroupName=C Tool
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
#ifdef Preview
; Only for looking at the pages without the Admin prompt; never shipped.
PrivilegesRequired=lowest
#else
PrivilegesRequired=admin
#endif
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
WizardStyle=modern
DisableWelcomePage=no
WizardImageFile=wizard.bmp,wizard@2x.bmp
WizardSmallImageFile=wizard-small.bmp,wizard-small@2x.bmp
SetupIconFile=..\App\Assets\ctool.ico
UninstallDisplayIcon={app}\current\CTool.exe
UninstallDisplayName=C Tool
OutputDir=..\Releases
OutputBaseFilename=CTool-Setup
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=yes
ShowLanguageDialog=yes
VersionInfoVersion={#AppVersion}
VersionInfoProductName=C Tool
VersionInfoProductVersion={#AppVersion}
VersionInfoDescription=C Tool Setup

[Languages]
Name: "ar"; MessagesFile: "compiler:Languages\Arabic.isl"; InfoBeforeFile: "privacy-ar.txt"
Name: "en"; MessagesFile: "compiler:Default.isl"; InfoBeforeFile: "privacy-en.txt"

[CustomMessages]
ar.ExplorerMenu=زرار «افتح في خريطة C Tool» لما تدوس كليك يمين على أي فولدر أو قرص
en.ExplorerMenu=Add "Open in C Tool map" to the right-click menu of folders and drives
ar.MapVerb=افتح في خريطة C Tool
en.MapVerb=Open in C Tool map

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "explorermenu"; Description: "{cm:ExplorerMenu}"; GroupDescription: "{cm:AdditionalIcons}"

[Registry]
; current\CTool.exe keeps its path across updates. %V is the folder or drive that was right-clicked.
Root: HKA; Subkey: "Software\Classes\Directory\shell\CTool.Map"; ValueType: string; ValueName: ""; ValueData: "{cm:MapVerb}"; Flags: uninsdeletekey; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\shell\CTool.Map"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\current\CTool.exe"; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\shell\CTool.Map\command"; ValueType: string; ValueName: ""; ValueData: """{app}\current\CTool.exe"" --map ""%V"""; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\Background\shell\CTool.Map"; ValueType: string; ValueName: ""; ValueData: "{cm:MapVerb}"; Flags: uninsdeletekey; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\Background\shell\CTool.Map"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\current\CTool.exe"; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\Background\shell\CTool.Map\command"; ValueType: string; ValueName: ""; ValueData: """{app}\current\CTool.exe"" --map ""%V"""; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Drive\shell\CTool.Map"; ValueType: string; ValueName: ""; ValueData: "{cm:MapVerb}"; Flags: uninsdeletekey; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Drive\shell\CTool.Map"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\current\CTool.exe"; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Drive\shell\CTool.Map\command"; ValueType: string; ValueName: ""; ValueData: """{app}\current\CTool.exe"" --map ""%V"""; Tasks: explorermenu

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\C Tool"; Filename: "{app}\C Tool.exe"; IconFilename: "{app}\current\CTool.exe"
Name: "{autodesktop}\C Tool"; Filename: "{app}\C Tool.exe"; IconFilename: "{app}\current\CTool.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\C Tool.exe"; Description: "{cm:LaunchProgram,C Tool}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; The weekly cleanup and space alert must not keep pointing at a deleted exe.
Filename: "schtasks.exe"; Parameters: "/Delete /TN ""CTool\AutoClean"" /F"; Flags: runhidden; RunOnceId: "DelAutoClean"
Filename: "schtasks.exe"; Parameters: "/Delete /TN ""CTool\SpaceAlert"" /F"; Flags: runhidden; RunOnceId: "DelSpaceAlert"

[UninstallDelete]
; Updates add files the installer never saw; remove the whole folder. Settings and history stay in %LOCALAPPDATA%\CTool.
Type: filesandordirs; Name: "{app}"

[Code]
// Version 2.1.0 had a one-click installer into %LOCALAPPDATA%\CToolApp. Remove that copy so only this one stays.
// Settings and history live in %LOCALAPPDATA%\CTool and are not touched.
procedure CurStepChanged(CurStep: TSetupStep);
var
  Cmd: String;
  Code: Integer;
begin
  if (CurStep = ssInstall) and RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\CToolApp', 'InstallLocation', Cmd) then
  begin
    Cmd := AddBackslash(Cmd) + 'Update.exe';
    if FileExists(Cmd) then
      Exec(Cmd, '--uninstall --silent', '', SW_HIDE, ewWaitUntilTerminated, Code);
  end;
end;
