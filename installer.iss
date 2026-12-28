; Inno Setup script for DSH WSL Shell.
; Build through package.ps1, which supplies MyAppVersion, MyAppVersionTag and MyAppVersion4.

#ifndef MyAppVersion
  #define MyAppVersion "0.0.0"
#endif
#ifndef MyAppVersionTag
  #define MyAppVersionTag "v0.0.0"
#endif
#ifndef MyAppVersion4
  #define MyAppVersion4 "0.0.0.0"
#endif

#define AppName "DSH WSL Shell"
#define AppPublisher "lululudesuwa"
#define AppUrl "https://github.com/lululudesuwa/dsh-wsl-shell"
#define AppExeName "DSH WSL Shell.exe"

[Setup]
AppId={{0C732FAB-59B5-4E29-9208-830766A60778}
AppName={#AppName}
AppVersion={#MyAppVersion}
AppVerName={#AppName} {#MyAppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
AppCopyright=Copyright (c) 2026 {#AppPublisher}
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
UsePreviousAppDir=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=artifacts
OutputBaseFilename=dsh-wsl-shell-{#MyAppVersionTag}-windows-x64-setup
SetupIconFile=assets\app.ico
UninstallDisplayIcon={app}\{#AppExeName}
UninstallDisplayName={#AppName}
VersionInfoVersion={#MyAppVersion4}
VersionInfoCompany={#AppPublisher}
VersionInfoDescription={#AppName} Setup
VersionInfoProductName={#AppName}
VersionInfoProductTextVersion={#MyAppVersion}
VersionInfoTextVersion={#MyAppVersion}
LicenseFile=LICENSE
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
SetupLogging=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "dist\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#AppName}}"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent

[Code]
function IsShellRunning(): Boolean;
begin
  Result := CheckForMutexes('Local\DshWslShell.SingleInstance');
end;

procedure StopRunningShell();
var
  ResultCode: Integer;
  I: Integer;
begin
  if not FileExists(ExpandConstant('{app}\{#AppExeName}')) then
    Exit;
  if not IsShellRunning() then
    Exit;
  Exec(ExpandConstant('{app}\{#AppExeName}'), '--exit',
    ExtractFileDir(ExpandConstant('{app}\{#AppExeName}')), SW_HIDE,
    ewWaitUntilTerminated, ResultCode);
  for I := 1 to 50 do
  begin
    if not IsShellRunning() then
      Break;
    Sleep(200);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopRunningShell();
  if IsShellRunning() then
    Result := 'DSH WSL Shell is still running. Exit it from the tray menu and try again.'
  else
    Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    StopRunningShell();
end;
