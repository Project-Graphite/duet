[Setup]
AppId={{C8365C98-0A79-490F-947E-29451C267A86}
AppName=Duet
AppVersion={#AppVersion}
AppVerName=Duet {#AppVersion}
AppPublisher=Project Graphite
AppPublisherURL=https://github.com/Project-Graphite/duet
AppSupportURL=https://github.com/Project-Graphite/duet/issues
AppUpdatesURL=https://github.com/Project-Graphite/duet/releases
VersionInfoVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\Duet
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputBaseFilename=Duet-Setup-{#AppVersion}
SetupIconFile=..\assets\app.ico
UninstallDisplayIcon={app}\Duet.exe
UninstallDisplayName=Duet
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=no

[Tasks]
Name: "startup"; Description: "Start Duet when I sign in"

[Files]
Source: "{#SourceDir}\Duet.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\engine\*"; DestDir: "{app}\engine"; Flags: ignoreversion recursesubdirs

[InstallDelete]
Type: filesandordirs; Name: "{localappdata}\Duet\engine"

[Icons]
Name: "{userprograms}\Duet"; Filename: "{app}\Duet.exe"; Comment: "Your Android phone's audio, screen and notifications on this PC"
Name: "{userstartup}\Duet"; Filename: "{app}\Duet.exe"; Parameters: "--background"; Tasks: startup

[Run]
Filename: "{app}\Duet.exe"; Description: "Open Duet"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: files; Name: "{userstartup}\Duet.lnk"

[Code]
procedure QuitRunningDuet();
var
  Installed: String;
  ExitCode: Integer;
begin
  Installed := ExpandConstant('{localappdata}\Programs\Duet\Duet.exe');
  if FileExists(Installed) then
  begin
    Exec(Installed, '--quit', '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
    Sleep(1500);
  end;
end;

function InitializeSetup(): Boolean;
begin
  QuitRunningDuet();
  Result := True;
end;

function InitializeUninstall(): Boolean;
begin
  QuitRunningDuet();
  Result := True;
end;
