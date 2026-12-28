; Solix Taskbar - Inno Setup 6 Installer & Uninstaller Script
; Builds a professional Windows 10 x64 Setup EXE with full uninstaller.

#define MyAppName "Solix Taskbar"
#define MyAppVersion "0.1.0"
#define MyAppPublisher "Solix"
#define MyAppExeName "SolixTaskbar.exe"
#define PublishDir "..\publish\win-x64"

[Setup]
AppId={{8F4C7E21-6A9B-4D3E-B51F-2E8C9A1D7042}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} v{#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\{#MyAppName}
DefaultGroupName={#MyAppName}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=SolixTaskbar-Setup-{#MyAppVersion}-x64
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\SolixTaskbar\Resources\Icons\solix.ico
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "SolixTaskbar"; Flags: uninsdeletevalue

[Code]
function FindWindow(lpClassName: string; lpWindowName: string): HWND;
  external 'FindWindowW@user32.dll stdcall';

function FindWindowEx(hwndParent: HWND; hwndChildAfter: HWND; lpszClass: string; lpszWindow: string): HWND;
  external 'FindWindowExW@user32.dll stdcall';

function ShowWindow(hWnd: HWND; nCmdShow: Integer): BOOL;
  external 'ShowWindow@user32.dll stdcall';

procedure RestoreNativeTaskbar();
var
  hwnd: HWND;
begin
  hwnd := FindWindow('Shell_TrayWnd', '');
  if hwnd <> 0 then
    ShowWindow(hwnd, SW_SHOW);

  // Also restore any secondary monitor taskbars
  hwnd := FindWindowEx(0, 0, 'Shell_SecondaryTrayWnd', '');
  while hwnd <> 0 do
  begin
    ShowWindow(hwnd, SW_SHOW);
    hwnd := FindWindowEx(0, hwnd, 'Shell_SecondaryTrayWnd', '');
  end;
end;

procedure StopRunningSolixTaskbar();
var
  ResultCode: Integer;
begin
  // Force-close any running instance so file locks cannot block install/uninstall.
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#MyAppExeName}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(400);
end;

function InitializeSetup(): Boolean;
begin
  StopRunningSolixTaskbar();
  RestoreNativeTaskbar();
  Result := True;
end;

function InitializeUninstall(): Boolean;
begin
  StopRunningSolixTaskbar();
  RestoreNativeTaskbar();
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: string;
begin
  if CurUninstallStep = usUninstall then
  begin
    StopRunningSolixTaskbar();
    RestoreNativeTaskbar();
  end;

  if CurUninstallStep = usPostUninstall then
  begin
    // Ensure installation folder is completely removed even if unlocked late.
    if DirExists(ExpandConstant('{app}')) then
      DelTree(ExpandConstant('{app}'), True, True, True);

    DataDir := ExpandConstant('{localappdata}\SolixTaskbar');
    if DirExists(DataDir) then
    begin
      if MsgBox('Remove saved Solix Taskbar settings and logs as well?', mbConfirmation, MB_YESNO) = IDYES then
      begin
        DelTree(DataDir, True, True, True);
      end;
    end;

    RestoreNativeTaskbar();
  end;
end;

