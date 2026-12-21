#ifndef AppVersion
  #define AppVersion "3.5.0"
#endif

[Setup]
AppId={{67B3F32D-B9E9-4B67-B297-F9AE251A62E2}
AppName=TetherDisplay
AppVersion={#AppVersion}
#ifdef NumericVersion
VersionInfoVersion={#NumericVersion}
VersionInfoTextVersion={#NumericVersion}
#else
VersionInfoVersion={#AppVersion}
VersionInfoTextVersion={#AppVersion}.0
#endif
VersionInfoProductTextVersion={#AppVersion}
AppPublisher=TetherDisplay
AppPublisherURL=https://github.com/caca0638/tetherdisplay
DefaultDirName={autopf}\TetherDisplay
PrivilegesRequired=admin
DisableDirPage=yes
UsePreviousAppDir=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\TetherDisplay.exe
SetupIconFile=..\assets\TetherDisplay.ico
OutputDir=..\dist
OutputBaseFilename=TetherDisplay-Setup
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"

[CustomMessages]
english.UninstallRevertPrompt=Restore the original Windows and Apollo settings from backup before removing TetherDisplay?%n%nYes runs install.ps1 -RevertAll and may replace later changes. No keeps your current settings. Both choices keep the backups.
turkish.UninstallRevertPrompt=TetherDisplay kaldırılmadan önce Windows ve Apollo ayarları yedekten ilk hâline döndürülsün mü?%n%nEvet seçeneği install.ps1 -RevertAll komutunu çalıştırır ve sonradan yaptığınız değişikliklerin üzerine yazabilir. Hayır seçeneği mevcut ayarları korur. Her iki durumda da yedekler saklanır.
english.UninstallRevertFailed=Restoration failed or was incomplete. Your backups were kept intact. Uninstallation will continue. Reinstall TetherDisplay to retry restoration.
turkish.UninstallRevertFailed=Geri yükleme başarısız oldu veya tamamlanamadı. Yedekleriniz korundu. Kaldırma işlemine devam edilecek. Geri yüklemeyi yeniden denemek için TetherDisplay’i tekrar kurun.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\TetherDisplay.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\Start-TetherDisplay.bat"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dependency-hashes.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.tr.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\SECURITY.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\scripts\install.ps1"; DestDir: "{app}\scripts"; Flags: ignoreversion
Source: "..\scripts\connect.ps1"; DestDir: "{app}\scripts"; Flags: ignoreversion
Source: "..\scripts\dependencies.ps1"; DestDir: "{app}\scripts"; Flags: ignoreversion
Source: "..\assets\TetherDisplay-cover.png"; DestDir: "{app}\assets"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\TetherDisplay"; Filename: "{app}\TetherDisplay.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\TetherDisplay"; Filename: "{app}\TetherDisplay.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\TetherDisplay.exe"; Description: "{cm:LaunchProgram,TetherDisplay}"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ResultCode: Integer;
  Started: Boolean;
begin
  if CurUninstallStep <> usUninstall then Exit;
  if UninstallSilent() then Exit;
  if MsgBox(ExpandConstant('{cm:UninstallRevertPrompt}'), mbConfirmation, MB_YESNO) <> IDYES then Exit;

  Started := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    ExpandConstant('-NoProfile -ExecutionPolicy Bypass -File "{app}\scripts\install.ps1" -RevertAll -NoPause'),
    ExpandConstant('{app}'), SW_SHOW, ewWaitUntilTerminated, ResultCode);
  if (not Started) or (ResultCode <> 0) then
    MsgBox(ExpandConstant('{cm:UninstallRevertFailed}'), mbError, MB_OK);
end;

