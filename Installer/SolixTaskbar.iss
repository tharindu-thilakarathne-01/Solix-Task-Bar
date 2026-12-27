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

[Code]
function FindWindow(lpClassName: string; lpWindowName: string): HWND;
  external 'FindWindowW@user32.dll stdcall';

function ShowWindow(hWnd: HWND; nCmdShow: Integer): BOOL;
  external 'ShowWindow@user32.dll stdcall';

procedure RestoreNativeTaskbar();
var
  hwnd: HWND;
begin
  hwnd := FindWindow('Shell_TrayWnd', '');
  if hwnd <> 0 then
    ShowWindow(hwnd, SW_SHOW);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: string;
begin
  if CurUninstallStep = usUninstall then
  begin
    // Safety: always ensure the original Windows 10 taskbar is visible during uninstall.
    RestoreNativeTaskbar();
  end;

  if CurUninstallStep = usPostUninstall then
  begin
    DataDir := ExpandConstant('{localappdata}\SolixTaskbar');
    if DirExists(DataDir) then
    begin
      if MsgBox('Remove saved Solix Taskbar settings and logs as well?', mbConfirmation, MB_YESNO) = IDYES then
      begin
        DelTree(DataDir, True, True, True);
      end;
    end;
  end;
end;

