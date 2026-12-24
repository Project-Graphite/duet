[Setup]
AppId={{C8365C98-0A79-490F-947E-29451C267A86}
AppName=Duet
AppVersion={#AppVersion}
AppVerName=Duet {#AppVersion}
AppPublisher=Project Graphite
AppPublisherURL=https://github.com/Project-Graphite/duet
AppSupportURL=https://github.com/Project-Graphite/duet/issues
AppUpdatesURL=https://github.com/Project-Graphite/duet/releases
AppCopyright=Copyright (c) 2026 Project Graphite contributors
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\Duet
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=no
DisableReadyPage=yes
LicenseFile={#SourceDir}\legal\LICENSE
InfoBeforeFile={#AssetDir}\privacy-and-terms.rtf
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputBaseFilename=Duet-Setup-{#AppVersion}
SetupIconFile=..\assets\app.ico
UninstallDisplayIcon={app}\Duet.exe
UninstallDisplayName=Duet
WizardStyle=modern dark hidebevels
WizardBackColor=#0c0c0e
WizardImageBackColor=#0c0c0e
WizardSmallImageBackColor=#0c0c0e
WizardImageFile={#AssetDir}\wizard-*.png
WizardSmallImageFile={#AssetDir}\small-*.png
Compression=lzma2
SolidCompression=yes
CloseApplications=no
#ifdef SignTool
SignTool={#SignTool}
#endif

[LangOptions]
DialogFontName=Segoe UI Variable Text
WelcomeFontName=Segoe UI Variable Display
WelcomeFontSize=16

[Messages]
SetupWindowTitle=%1 Setup
WelcomeLabel1=Welcome to Duet
WelcomeLabel2=Duet brings your Android phone to this PC: its notifications, sound, screen, files and camera. The phone and the PC talk directly over Wi-Fi, Bluetooth or the internet when you turn on Away mode.%n%nSetup will install [name/ver] for everyone who uses this PC. On Windows 11 it can also offer the phone as a camera to every app on this PC, which means registering a virtual camera for all users. That is why Windows asks for administrator rights.
WizardLicense=Licence
LicenseLabel=Duet is free and open source.
LicenseLabel3=Please read the licence. You need to accept it to install Duet.
LicenseAccepted=I &accept the licence
LicenseNotAccepted=I &do not accept the licence
WizardInfoBefore=Privacy and terms
InfoBeforeLabel=Duet keeps everything between your phone and this PC. This is exactly what it handles, and the terms for using it.
InfoBeforeClickLabel=Read them, then tick the box to continue.
WizardSelectTasks=Options
SelectTasksDesc=Choose how Duet fits into this PC.
SelectTasksLabel2=Choose what you would like, then click Install.
FinishedHeadingLabel=Duet is installed
FinishedLabel=Find Duet next to the clock on the taskbar, or in the Start menu. Pair it with Duet on your phone and you are set.
ClickFinish=Click Finish to close Setup.

[Tasks]
Name: "startup"; Description: "Start Duet when I sign in"; Check: not IsUpgrade
Name: "desktopicon"; Description: "Add a shortcut to the desktop"; Flags: unchecked
Name: "camera"; Description: "Offer the phone as a camera on this PC"; MinVersion: 10.0.22000
Name: "sendto"; Description: "Add Duet phone to the Send to menu in File Explorer"
Name: "shellverb"; Description: "Add Send to phone with Duet to the right-click menu of files"; Flags: unchecked

[Files]
Source: "{#SourceDir}\Duet.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\DuetMedia.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\graphite_notifications.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\engine\*"; DestDir: "{app}\engine"; Flags: ignoreversion recursesubdirs
Source: "{#SourceDir}\camera\DuetCamera.dll"; DestDir: "{app}\camera"; Tasks: camera; Flags: ignoreversion regserver
Source: "{#SourceDir}\legal\*"; DestDir: "{app}\legal"; Flags: ignoreversion
Source: "{#SourceDir}\DuetService.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\DuetDesktopHost.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#AssetDir}\phone-qr.bmp"; Flags: dontcopy

[InstallDelete]
Type: filesandordirs; Name: "{localappdata}\Duet\engine"
Type: filesandordirs; Name: "{app}\engine"
Type: filesandordirs; Name: "{app}\legal"
Type: files; Name: "{autodesktop}\Duet.lnk"; Tasks: not desktopicon
Type: files; Name: "{sendto}\Duet phone.lnk"; Tasks: not sendto

[Registry]
Root: HKLM; Subkey: "Software\Classes\duet"; ValueType: string; ValueData: "URL:Duet invite"; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\Classes\duet"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKLM; Subkey: "Software\Classes\duet\shell\open\command"; ValueType: string; ValueData: """{app}\Duet.exe"" ""%1"""
Root: HKLM; Subkey: "Software\Classes\*\shell\Duet.SendToPhone"; ValueType: string; ValueData: "Send to phone with Duet"; Flags: uninsdeletekey; Tasks: shellverb
Root: HKLM; Subkey: "Software\Classes\*\shell\Duet.SendToPhone"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\Duet.exe"""; Tasks: shellverb
Root: HKLM; Subkey: "Software\Classes\*\shell\Duet.SendToPhone\command"; ValueType: string; ValueData: """{app}\Duet.exe"" --send ""%1"""; Tasks: shellverb

[Icons]
Name: "{autoprograms}\Duet"; Filename: "{app}\Duet.exe"; Comment: "Your Android phone's audio, screen and notifications on this PC"; AppUserModelID: "ProjectGraphite.Duet"
Name: "{autodesktop}\Duet"; Filename: "{app}\Duet.exe"; Comment: "Your Android phone's audio, screen and notifications on this PC"; Tasks: desktopicon

[Run]
Filename: "{app}\Duet.exe"; Parameters: "--remove-per-user-install"; Flags: runasoriginaluser
Filename: "{app}\DuetService.exe"; Parameters: "--install"; Flags: runhidden
Filename: "{app}\Duet.exe"; Parameters: "--start-at-sign-in"; Tasks: startup; Flags: runasoriginaluser
Filename: "{app}\Duet.exe"; Parameters: "--add-send-to"; Tasks: sendto; Flags: runasoriginaluser runhidden
Filename: "{app}\Duet.exe"; Description: "Open Duet"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Duet.exe"; Flags: nowait runasoriginaluser; Check: RelaunchRequested

[UninstallRun]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""Duet Away"""; Flags: runhidden; RunOnceId: "DuetAwayFirewall"

[UninstallRun]
Filename: "{app}\DuetService.exe"; Parameters: "--uninstall"; RunOnceId: "DuetServiceUninstall"; Flags: runhidden

[Code]
const
  ProfileList = 'SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{C8365C98-0A79-490F-947E-29451C267A86}_is1';
  FilesInUse = 'Duet''s files are still in use. Quit Duet for everyone signed in to this PC (right-click the Duet icon next to the clock, then Quit) and close any app that is using the Duet camera, then try again. Restarting the PC also frees them.';

var
  Acknowledgement: TNewCheckBox;
  PhoneCode: TBitmapImage;
  Installed: Boolean;
  ServiceStopped: Boolean;

function RelaunchRequested(): Boolean;
var
  I: Integer;
begin
  Result := False;
  if WizardSilent then
    for I := 1 to ParamCount do
      if CompareText(ParamStr(I), '/RELAUNCH') = 0 then
        Result := True;
end;

function IsUpgrade(): Boolean;
begin
  Result := RegKeyExists(HKLM, UninstallKey) or RegKeyExists(HKCU, UninstallKey);
end;

procedure AcknowledgementClick(Sender: TObject);
begin
  WizardForm.NextButton.Enabled := Acknowledgement.Checked;
end;

procedure InitializeWizard();
var
  PhoneTitle: TNewStaticText;
  PhoneText: TNewStaticText;
begin
  Acknowledgement := TNewCheckBox.Create(WizardForm);
  Acknowledgement.Parent := WizardForm.InfoBeforePage;
  Acknowledgement.Caption := 'I have &read the privacy policy and the terms of use';
  Acknowledgement.SetBounds(WizardForm.InfoBeforeMemo.Left, WizardForm.InfoBeforeMemo.Top + WizardForm.InfoBeforeMemo.Height - ScaleY(20), WizardForm.InfoBeforeMemo.Width, ScaleY(20));
  Acknowledgement.Anchors := [akLeft, akRight, akBottom];
  Acknowledgement.OnClick := @AcknowledgementClick;
  WizardForm.InfoBeforeMemo.Height := WizardForm.InfoBeforeMemo.Height - ScaleY(30);

  ExtractTemporaryFile('phone-qr.bmp');
  PhoneCode := TBitmapImage.Create(WizardForm);
  PhoneCode.Parent := WizardForm.FinishedPage;
  PhoneCode.Stretch := True;
  PhoneCode.Bitmap.LoadFromFile(ExpandConstant('{tmp}\phone-qr.bmp'));
  PhoneCode.SetBounds(WizardForm.FinishedLabel.Left, WizardForm.FinishedPage.ClientHeight - ScaleY(124), ScaleX(104), ScaleY(104));
  PhoneCode.Anchors := [akLeft, akBottom];

  PhoneTitle := TNewStaticText.Create(WizardForm);
  PhoneTitle.Parent := WizardForm.FinishedPage;
  PhoneTitle.Caption := 'Get Duet for your phone';
  PhoneTitle.Font.Style := [fsBold];
  PhoneTitle.Left := PhoneCode.Left + PhoneCode.Width + ScaleX(16);
  PhoneTitle.Top := PhoneCode.Top + ScaleY(8);
  PhoneTitle.Anchors := [akLeft, akBottom];

  PhoneText := TNewStaticText.Create(WizardForm);
  PhoneText.Parent := WizardForm.FinishedPage;
  PhoneText.AutoSize := False;
  PhoneText.WordWrap := True;
  PhoneText.Caption := 'Scan the code with the phone''s camera, or open this address on the phone:' + #13#10 + '{#ReleasesUrl}';
  PhoneText.SetBounds(PhoneTitle.Left, PhoneTitle.Top + PhoneTitle.Height + ScaleY(6), WizardForm.FinishedPage.ClientWidth - PhoneTitle.Left - ScaleX(16), ScaleY(60));
  PhoneText.Anchors := [akLeft, akRight, akBottom];
  WizardForm.AdjustLabelHeight(PhoneText);
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpInfoBefore then
    WizardForm.NextButton.Enabled := Acknowledgement.Checked or WizardSilent
  else if CurPageID = wpSelectTasks then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall)
  else if CurPageID = wpFinished then
    WizardForm.RunList.Height := PhoneCode.Top - WizardForm.RunList.Top - ScaleY(12);
end;

function ReleaseDuetFiles(): Boolean;
var
  App: String;
  Waited: Integer;
  ExitCode: Integer;
begin
  Result := True;
  if not DirExists(ExpandConstant('{app}')) then Exit;
  if FileExists(ExpandConstant('{app}\DuetService.exe')) then
  begin
    ServiceStopped := True;
    Exec(ExpandConstant('{app}\DuetService.exe'), '--stop', '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
  end;
  if FileExists(ExpandConstant('{app}\Duet.exe')) then
  begin
    Exec(ExpandConstant('{app}\Duet.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
    Waited := 0;
    while CheckForMutexes('Duet.App') and (Waited < 10000) do
    begin
      Sleep(250);
      Waited := Waited + 250;
    end;
  end;
  App := ExpandConstant('{app}');
  StringChangeEx(App, '''', '''''', True);
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -Command "Get-Process adb -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq ''' + App + '\engine\adb.exe'' } | ForEach-Object { $_.Kill(); $_.WaitForExit(5000) | Out-Null }; $ErrorActionPreference = ''Stop''; if (Test-Path ''' + App + '\camera'') { Get-Service FrameServer, FrameServerMonitor -ErrorAction SilentlyContinue | Stop-Service -Force }; Get-ChildItem ''' + App + ''' -File -Recurse -Exclude unins* | ForEach-Object { [IO.File]::Open($_.FullName, ''Open'', ''ReadWrite'', ''None'').Dispose() }"',
    '', SW_HIDE, ewWaitUntilTerminated, ExitCode) and (ExitCode = 0);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  if ReleaseDuetFiles() then
    Result := ''
  else
    Result := FilesInUse;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Camera: String;
  ExitCode: Integer;
begin
  if CurStep = ssPostInstall then
  begin
    Exec(ExpandConstant('{sys}\netsh.exe'), 'advfirewall firewall delete rule name="Duet Away"', '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
    if not Exec(ExpandConstant('{sys}\netsh.exe'), 'advfirewall firewall add rule name="Duet Away" dir=in action=allow protocol=TCP localport=47824 program="' + ExpandConstant('{app}\Duet.exe') + '"', '', SW_HIDE, ewWaitUntilTerminated, ExitCode) then
      Log('Setup could not start netsh to add the Duet Away firewall rule: ' + SysErrorMessage(ExitCode))
    else if ExitCode <> 0 then
      Log('Setup could not add the Duet Away firewall rule (netsh exit code ' + IntToStr(ExitCode) + ').');
    if not WizardIsTaskSelected('shellverb') then
      RegDeleteKeyIncludingSubkeys(HKLM, 'Software\Classes\*\shell\Duet.SendToPhone');
    Installed := True;
  end;
  Camera := ExpandConstant('{app}\camera\DuetCamera.dll');
  if (CurStep <> ssInstall) or WizardIsTaskSelected('camera') or not FileExists(Camera) then Exit;
  if not Exec(ExpandConstant('{sys}\regsvr32.exe'), '/s /u "' + Camera + '"', '', SW_HIDE, ewWaitUntilTerminated, ExitCode) then
    RaiseException('Setup could not start regsvr32 to remove the Duet camera: ' + SysErrorMessage(ExitCode));
  if ExitCode <> 0 then
    RaiseException('Setup could not unregister the Duet camera (regsvr32 exit code ' + IntToStr(ExitCode) + '). Restart the PC and run Setup again.');
  if not DeleteFile(Camera) then
    RaiseException('Setup unregistered the Duet camera but could not delete ' + Camera + '. Restart the PC and run Setup again.');
end;

procedure DeinitializeSetup();
var
  App: String;
  ResultCode: Integer;
begin
  if ServiceStopped and not Installed then
    Exec(ExpandConstant('{app}\DuetService.exe'), '--install', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  if Installed or not RelaunchRequested() then Exit;
  try
    App := ExpandConstant('{app}\Duet.exe');
  except
    Exit;
  end;
  if FileExists(App) then
    ExecAsOriginalUser(App, '', '', SW_SHOWNORMAL, ewNoWait, ResultCode);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Profiles: TArrayOfString;
  Roaming: String;
  I: Integer;
begin
  if (CurUninstallStep <> usPostUninstall) or not RegGetSubkeyNames(HKLM, ProfileList, Profiles) then
    Exit;
  for I := 0 to GetArrayLength(Profiles) - 1 do
    if RegQueryStringValue(HKLM, ProfileList + '\' + Profiles[I], 'ProfileImagePath', Roaming) and (Pos('%', Roaming) = 0) then begin
      Roaming := Roaming + '\AppData\Roaming\Microsoft\Windows\';
      DeleteFile(Roaming + 'Start Menu\Programs\Startup\Duet.lnk');
      DeleteFile(Roaming + 'SendTo\Duet phone.lnk');
    end;
end;

function InitializeUninstall(): Boolean;
begin
  Result := ReleaseDuetFiles();
  if not Result then
    SuppressibleMsgBox(FilesInUse, mbError, MB_OK, IDOK);
end;
