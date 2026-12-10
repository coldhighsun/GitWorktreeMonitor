; Inno Setup 7 script for Git Worktree Monitor.
; Compile through build/windows/package.ps1, which passes the defines below:
;   /DAppVersion=1.2.3 /DRid=win-x64 /DPublishDir=<dir> /DOutputDir=<dir>
#ifndef AppVersion
  #error AppVersion is not defined (pass /DAppVersion=x.y.z)
#endif
#ifndef Rid
  #define Rid "win-x64"
#endif
#ifndef PublishDir
  #error PublishDir is not defined (pass /DPublishDir=<dir>)
#endif
#ifndef OutputDir
  #define OutputDir "dist"
#endif

#define AppName "Git Worktree Monitor"
#define AppExe "git-worktree-monitor-desktop.exe"

[Setup]
AppId={{6F0D5C4E-3B1A-4C7E-9A52-8E2D7B6C1F34}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=coldhighsun
AppPublisherURL=https://github.com/coldhighsun/GitWorktreeMonitor
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
UninstallDisplayIcon={app}\{#AppExe}
OutputDir={#OutputDir}
OutputBaseFilename=git-worktree-monitor-desktop-v{#AppVersion}-{#Rid}-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
; The program lives in the tray, so close it (without asking) before files are replaced.
CloseApplications=force
CloseApplicationsFilter={#AppExe}
RestartApplications=no
#if Rid == "win-arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
// Forcefully ends the running program; a missing process is not an error.
procedure StopRunningApp();
var
  resultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, resultCode);
end;

// Called right before files are copied.
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopRunningApp();
  Result := '';
end;

// Called when the uninstaller moves on; stop the app only after the user confirmed the uninstall.
procedure CurrentUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    StopRunningApp();
  end;
end;
