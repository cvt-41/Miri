; Miri setup wizard (Inno Setup 6). Built by installer\build.ps1, which passes /DAppVer and writes dist\license.txt
; and the two wizard images first. Per-user install, no admin. Silent update (built-in updater):
;   Miri-Setup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /TASKS=""   -> keeps Start with Windows, skips Ollama, restarts Miri

#ifndef AppVer
  #define AppVer "0.0.0"
#endif

[Setup]
AppId={{B7E2D1A4-5C3F-4E8B-9A61-2F0D7C9E4B13}
AppName=Miri
AppVersion={#AppVer}
AppVerName=Miri {#AppVer}
AppPublisher=Miri (open source, MIT)
AppPublisherURL=https://github.com/cvt-41/Miri
DefaultDirName={localappdata}\Programs\Miri
DefaultGroupName=Miri
DisableProgramGroupPage=yes
; fixed per-user folder (like before), so uninstall can safely remove the whole folder
DisableDirPage=yes
; don't reuse the last run's tasks: a silent update passes none, which would untick everything next time
UsePreviousTasks=no
DisableWelcomePage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
LicenseFile=..\dist\license.txt
SetupIconFile=..\src\Miri.App\miri.ico
UninstallDisplayIcon={app}\Miri.App.exe
UninstallDisplayName=Miri
WizardStyle=modern
WizardImageFile=..\dist\wizard-large.bmp
WizardSmallImageFile=..\dist\wizard-small.bmp
OutputDir=..\dist
OutputBaseFilename=Miri-Setup
Compression=lzma2/max
SolidCompression=yes
CloseApplications=force

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"
Name: startup; Description: "Start Miri when Windows starts"; Flags: unchecked
Name: ollama; Description: "Install Ollama if it's missing (Miri's local AI brain)"

[Files]
Source: "..\dist\Miri\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\PRIVACY.md"; DestDir: "{app}"; DestName: "PRIVACY.txt"; Flags: ignoreversion
Source: "THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Miri"; Filename: "{app}\Miri.App.exe"
Name: "{group}\Miri's House"; Filename: "{app}\Miri.Home.exe"
Name: "{group}\Uninstall Miri"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Miri"; Filename: "{app}\Miri.App.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Miri"; ValueData: """{app}\Miri.App.exe"""; Tasks: startup

[UninstallDelete]
; folders and the desktop shortcut left by the old PowerShell installer, which Inno didn't create; user data lives in %LOCALAPPDATA%\Miri
Type: filesandordirs; Name: "{app}"
Type: files; Name: "{autodesktop}\Miri.lnk"

[Run]
Filename: "{app}\Miri.Home.exe"; Flags: nowait; Check: HouseWasOpen
Filename: "{app}\Miri.App.exe"; Description: "Launch Miri"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Miri.App.exe"; Flags: nowait; Check: WizardSilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  OllamaUrl = 'https://ollama.com/download/OllamaSetup.exe';

var
  DownloadPage: TDownloadWizardPage;
  NeedOllama, HaveWinget, HouseOpen: Boolean;

function CmdOk(const Params: String): Boolean;
var Rc: Integer;
begin
  Result := Exec(ExpandConstant('{cmd}'), '/c ' + Params, '', SW_HIDE, ewWaitUntilTerminated, Rc) and (Rc = 0);
end;

function OllamaInstalled: Boolean;
begin
  Result := FileExists(ExpandConstant('{localappdata}\Programs\Ollama\ollama.exe')) or CmdOk('where ollama');
end;

function HouseWasOpen: Boolean;
begin
  Result := HouseOpen;
end;

{ stop Miri first (she would open the house again), then let the house put the user's wallpaper back and close }
procedure StopApps;
var Rc: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM Miri.App.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Rc);
  if FileExists(ExpandConstant('{app}\Miri.Home.exe')) then
    Exec(ExpandConstant('{app}\Miri.Home.exe'), '--restore', '', SW_HIDE, ewWaitUntilTerminated, Rc);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM Miri.Home.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Rc);
end;

{ stop running apps before files are replaced; an open house opens again afterwards }
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  HouseOpen := CheckForMutexes('Local\Miri.House.SingleInstance');
  StopApps;
  Result := '';
end;

procedure InitializeWizard;
begin
  DownloadPage := CreateDownloadPage('Downloading Ollama', 'Miri''s local AI runs on Ollama (ollama.com).', nil);
end;

{ "Start with Windows" starts ticked when it's on now (set by an earlier install or the tray) }
procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpSelectTasks) and RegValueExists(HKCU, RunKey, 'Miri') then
    WizardSelectTasks('startup');
end;

{ the Ollama download (only when winget can't install it) happens on the Ready page, with a progress bar }
function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpReady) and WizardIsTaskSelected('ollama') and not OllamaInstalled then
  begin
    NeedOllama := True;
    HaveWinget := CmdOk('where winget');
    if not HaveWinget then
    begin
      DownloadPage.Clear;
      DownloadPage.Add(OllamaUrl, 'OllamaSetup.exe', '');
      DownloadPage.Show;
      try
        try
          DownloadPage.Download;
        except
          Log('Ollama download failed: ' + GetExceptionMessage);   { never fail Miri's install over Ollama }
        end;
      finally
        DownloadPage.Hide;
      end;
    end;
  end;
end;

procedure InstallOllama;
var Rc: Integer; Setup: String;
begin
  try
    if HaveWinget then
      Exec('winget', 'install --id Ollama.Ollama -e', '', SW_SHOW, ewWaitUntilTerminated, Rc)
    else
    begin
      Setup := ExpandConstant('{tmp}\OllamaSetup.exe');
      if FileExists(Setup) then Exec(Setup, '', '', SW_SHOW, ewWaitUntilTerminated, Rc)
      else Log('Ollama setup not downloaded; skipped');
    end;
  except
    Log('Ollama install failed: ' + GetExceptionMessage);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    { the old PowerShell installer's Apps entry and uninstaller, replaced by Inno's own }
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\Miri');
    DeleteFile(ExpandConstant('{app}\uninstall.ps1'));
    { wizard install with "Start with Windows" unticked: turn it off (a silent update leaves it as it was) }
    if not WizardSilent and not WizardIsTaskSelected('startup') then
      RegDeleteValue(HKCU, RunKey, 'Miri');
    if NeedOllama then InstallOllama;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    StopApps;
  if CurUninstallStep = usPostUninstall then
    RegDeleteValue(HKCU, RunKey, 'Miri');   { also set from the tray, so remove it whoever added it; user data in %LOCALAPPDATA%\Miri stays }
end;
