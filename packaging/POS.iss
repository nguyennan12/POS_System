#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId=POS-System-Desktop
AppName=OraPos
AppVersion={#AppVersion}
SetupIconFile=..\src\POS.WinUI\Resources\Assets\logo.ico
UninstallDisplayIcon={app}\POS.WinUI.exe
DefaultDirName={localappdata}\Programs\OraPos
DefaultGroupName=OraPos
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
Name: "{group}\OraPos"; Filename: "{app}\POS.WinUI.exe"; IconFilename: "{app}\POS.WinUI.exe"; IconIndex: 0
Name: "{autodesktop}\OraPos"; Filename: "{app}\POS.WinUI.exe"; IconFilename: "{app}\POS.WinUI.exe"; IconIndex: 0

[InstallDelete]
Type: files; Name: "{userdesktop}\POS System.lnk"
Type: files; Name: "{userprograms}\POS System\POS System.lnk"

[Run]
Filename: "{app}\POS.WinUI.exe"; Description: "Open OraPos"; Flags: nowait postinstall skipifsilent
