#ifndef Payload
  #error Payload is required
#endif
[Setup]
AppId={{5B9BA1CA-6713-4340-A81C-A7C89C7EC8E1}
AppName=H1R0 TV Optimizer
AppVersion=0.3.0-alpha
AppPublisher=H1R0
DefaultDirName={localappdata}\Programs\H1R0 TV Optimizer
DefaultGroupName=H1R0 TV Optimizer
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19045
DisableProgramGroupPage=yes
OutputBaseFilename=H1R0-TV-Optimizer-0.3.0-alpha-win-x64-setup
Compression=lzma2
SolidCompression=yes
UninstallDisplayIcon={app}\H1R0.TV.Optimizer.exe

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\H1R0 TV Optimizer"; Filename: "{app}\H1R0.TV.Optimizer.exe"; WorkingDir: "{app}"
