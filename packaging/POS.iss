#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId=POS-System-Desktop
AppName=POS System
AppVersion={#AppVersion}
SetupIconFile=..\src\POS.WinUI\Resources\Assets\logo.ico
UninstallDisplayIcon={app}\POS.WinUI.exe
DefaultDirName={localappdata}\Programs\POS System
DefaultGroupName=POS System
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\artifacts\installer
OutputBaseFilename=POS-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Files]
Source: "..\artifacts\desktop\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\POS System"; Filename: "{app}\POS.WinUI.exe"; IconFilename: "{app}\POS.WinUI.exe"; IconIndex: 0
Name: "{autodesktop}\POS System"; Filename: "{app}\POS.WinUI.exe"; IconFilename: "{app}\POS.WinUI.exe"; IconIndex: 0

[Run]
Filename: "{app}\POS.WinUI.exe"; Description: "Open POS System"; Flags: nowait postinstall skipifsilent
