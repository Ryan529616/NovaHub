; The installer for Windows, made by installer/pack.py. For one user, without administrator rights.
; Conversations, sign-ins and settings are in %LOCALAPPDATA%\AgentHub, away from the program: an update never touches
; them, and removing the program asks first.
; Without a window: setup /VERYSILENT, and unins000.exe /VERYSILENT keeps them unless /DELETEDATA is given.
; Tests give other values for these two, so that they never touch an Agent Hub that is installed. With /DOpen a silent
; install also opens it, the way the last page does.
#ifndef Id
  #define Id "{B7E1D3C4-2F0A-4C59-9D3E-6A6B1C8F4E17}"
#endif
#ifndef Link
  #define Link "Agent Hub"
#endif
[Setup]
AppId={{#Id}
AppName=Agent Hub
AppVersion={#Version}
AppVerName=Agent Hub {#Version}
AppPublisher=Ryan529616
AppPublisherURL=https://github.com/Ryan529616/agent-hub
AppSupportURL=https://github.com/Ryan529616/agent-hub/issues
VersionInfoVersion={#Version}
DefaultDirName={autopf}\Agent Hub
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
DisableProgramGroupPage=yes
DisableWelcomePage=yes
DisableDirPage=auto
DisableReadyPage=yes
CloseApplications=no
; Setup never has more rights than its user, so this guard protects nothing here. Agent Hub would inherit it when Setup
; opens it, and could then not follow the folder links that Codex is installed behind.
RedirectionGuard=no
WizardStyle=modern
SetupIconFile=..\HubDesktop\orbit.ico
UninstallDisplayIcon={app}\HubDesktop\AgentHub.exe
UninstallDisplayName=Agent Hub
OutputDir={#Out}
OutputBaseFilename=Agent-Hub-{#Version}-setup
Compression=lzma2/max
SolidCompression=yes
LanguageDetectionMethod=uilanguage
ShowLanguageDialog=no

[Languages]
Name: "zh"; MessagesFile: "compiler:Default.isl,setup-zh.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
en.Desktop=Put an icon on the desktop
zh.Desktop=在桌面放一個圖示
en.Startup=Start in the notification area when I sign in to Windows
zh.Startup=登入 Windows 時自動在右下角啟動
en.Start=Open Agent Hub
zh.Start=打開 Agent Hub
en.StillOpen=Agent Hub is still open. Right-click its icon at the bottom right of the screen, choose “退出”, and then select Retry.
zh.StillOpen=Agent Hub 還開著。在螢幕右下角的圖示上按右鍵退出，再按「重試」。
en.DeleteData=Also delete your conversations, sign-ins and settings?%n%nThey are in %1.%n%nChoose No to keep them for the next time you install Agent Hub.
zh.DeleteData=對話、登入狀態和設定也要一起刪掉嗎？%n%n它們放在 %1。%n%n選「否」就留著，下次安裝 Agent Hub 還在。
en.Strange=There are other files in this folder. Choose an empty folder, or one that does not exist yet.
zh.Strange=這個資料夾裡有別的檔案。請選空的資料夾，或還不存在的資料夾。
en.WebView=Agent Hub needs Microsoft Edge WebView2, which this computer does not have.%n%nOpen Microsoft's download page?
zh.WebView=Agent Hub 需要 Microsoft Edge WebView2，這台電腦還沒有。%n%n要打開 Microsoft 的下載頁嗎？

[Messages]
en.SelectTasksLabel2=Choose what else to do, and then select Install.

[Tasks]
Name: "desktop"; Description: "{cm:Desktop}"; Flags: unchecked
Name: "startup"; Description: "{cm:Startup}"; Flags: unchecked

[Dirs]
Name: "{app}"; Flags: uninsalwaysuninstall

[InstallDelete]
; what an older version put here and this one may no longer have
Type: filesandordirs; Name: "{app}\dist"; Check: Updating
Type: filesandordirs; Name: "{app}\guest-dist"; Check: Updating
Type: filesandordirs; Name: "{app}\community"; Check: Updating
Type: filesandordirs; Name: "{app}\runtime"; Check: Updating
Type: filesandordirs; Name: "{app}\licenses"; Check: Updating
Type: filesandordirs; Name: "{app}\__pycache__"; Check: Updating
Type: files; Name: "{app}\*.py"; Check: Updating
Type: files; Name: "{userstartup}\{#Link}.lnk"; Tasks: not startup

[Files]
; the program first: with it there, the folder is known as this program's own, also when the rest was cut off
Source: "{#Source}\HubDesktop\AgentHub.exe"; DestDir: "{app}\HubDesktop"; Flags: ignoreversion
Source: "{#Source}\*"; Excludes: "\HubDesktop\AgentHub.exe"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{autoprograms}\{#Link}"; Filename: "{app}\HubDesktop\AgentHub.exe"; WorkingDir: "{app}"; AppUserModelID: "AgentHub.Desktop"
Name: "{autodesktop}\{#Link}"; Filename: "{app}\HubDesktop\AgentHub.exe"; WorkingDir: "{app}"; AppUserModelID: "AgentHub.Desktop"; Tasks: desktop
Name: "{userstartup}\{#Link}"; Filename: "{app}\HubDesktop\AgentHub.exe"; Parameters: "--background"; WorkingDir: "{app}"; AppUserModelID: "AgentHub.Desktop"; Tasks: startup

[Run]
Filename: "{app}\HubDesktop\AgentHub.exe"; Description: "{cm:Start}"; Flags: nowait postinstall skipifsilent
#ifdef Open
Filename: "{app}\HubDesktop\AgentHub.exe"; Parameters: "--background"; Flags: nowait
#endif

[Code]
var Update: Boolean;

function Updating: Boolean;
begin
  Result := Update;
end;

{ A program that runs cannot be opened for writing. }
function Free(const F: String): Boolean;
var S: TFileStream;
begin
  Result := not FileExists(F);
  if not Result then try
    S := TFileStream.Create(F, fmOpenReadWrite or fmShareExclusive);
    S.Free;
    Result := True;
  except
  end;
end;

function Ended(const Dir: String): Boolean;
begin
  Result := Free(Dir + '\HubDesktop\AgentHub.exe') and Free(Dir + '\runtime\python.exe');
end;

{ Asks the Agent Hub in this folder to end, and waits until it has. }
function Quit(const Dir: String; Silent: Boolean): Boolean;
var Code, I: Integer;
begin
  repeat
    Result := Ended(Dir);
    if not Result then begin
      Exec(Dir + '\HubDesktop\AgentHub.exe', '--exit', Dir, SW_HIDE, ewWaitUntilTerminated, Code);
      for I := 1 to 75 do begin
        Result := Ended(Dir);
        if Result then break;
        Sleep(200);
      end;
    end;
  until Result or Silent or (MsgBox(CustomMessage('StillOpen'), mbError, MB_RETRYCANCEL) <> IDRETRY);
end;

{ A folder with other things in it: an update would later delete those that have the name of a folder of the program. }
function Strange(const Dir: String): Boolean;
var F: TFindRec;
begin
  Result := False;
  if FileExists(Dir + '\HubDesktop\AgentHub.exe') then exit;
  if FindFirst(Dir + '\*', F) then try
    repeat
      Result := (F.Name <> '.') and (F.Name <> '..');
    until Result or not FindNext(F);
  finally
    FindClose(F);
  end;
end;

{ Without a window, PrepareToInstall says no instead. }
function NextButtonClick(Page: Integer): Boolean;
begin
  Result := (Page <> wpSelectDir) or WizardSilent or not Strange(WizardDirValue);
  if not Result then MsgBox(CustomMessage('Strange'), mbError, MB_OK);
end;

{ The last page before the files are copied: its button says so. }
procedure CurPageChanged(Page: Integer);
begin
  if Page = wpSelectTasks then WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  if Strange(ExpandConstant('{app}')) then begin
    Result := CustomMessage('Strange');
    exit;
  end;
  Update := FileExists(ExpandConstant('{app}\HubDesktop\AgentHub.exe')) and DirExists(ExpandConstant('{app}\runtime'));
  if not Quit(ExpandConstant('{app}'), WizardSilent) then Result := CustomMessage('StillOpen');
end;

function HasWebView: Boolean;
var Found: String;
begin
  Result := (RegQueryStringValue(HKLM32, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Found)
    or RegQueryStringValue(HKCU, 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Found))
    and (Found <> '') and (Found <> '0.0.0.0');
end;

procedure CurStepChanged(Step: TSetupStep);
var Code: Integer;
begin
  if (Step = ssPostInstall) and not WizardSilent and not HasWebView then
    if MsgBox(CustomMessage('WebView'), mbConfirmation, MB_YESNO) = IDYES then
      ShellExec('open', 'https://go.microsoft.com/fwlink/p/?LinkId=2124703', '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

function InitializeUninstall: Boolean;
begin
  Result := Quit(ExpandConstant('{app}'), UninstallSilent);
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var Data: String; I: Integer; Gone: Boolean;
begin
  if Step <> usPostUninstall then exit;
  Data := ExpandConstant('{localappdata}\AgentHub');
  if not DirExists(Data) then exit;
  if UninstallSilent then begin
    Gone := False;
    for I := 1 to ParamCount do if CompareText(ParamStr(I), '/DELETEDATA') = 0 then Gone := True;
  end else
    Gone := MsgBox(FmtMessage(CustomMessage('DeleteData'), [Data]), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
  if Gone then DelTree(Data, True, True, True);
end;
