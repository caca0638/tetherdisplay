#ifndef AppVersion
  #define AppVersion "3.4.0"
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

