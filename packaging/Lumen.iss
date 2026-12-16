[Setup]
AppId=Lumen.Download.Windows
AppName=Lumen
AppVersion={#Version}
VersionInfoVersion={#Version}.0
AppPublisher=Lumen
AppSupportURL=https://github.com/imdavidj13-droid/Download
DefaultDirName={localappdata}\Programs\Lumen
DefaultGroupName=Lumen
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
WizardStyle=modern
OutputDir=..\dist
OutputBaseFilename=LumenSetup
Compression=lzma2/fast
SolidCompression=yes
UninstallDisplayIcon={app}\Download.exe
CloseApplications=yes
RestartApplications=no
[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked
[Files]
Source: "..\artifacts\Download\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{group}\Lumen"; Filename: "{app}\Download.exe"
Name: "{autodesktop}\Lumen"; Filename: "{app}\Download.exe"; Tasks: desktopicon
[Run]
Filename: "{app}\Download.exe"; Description: "Launch Lumen"; Flags: nowait postinstall skipifsilent
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "Lumen"; ValueType: none; Flags: uninsdeletevalue
#define Host "NativeMessagingHosts\com.lumen.download"
Root: HKCU; Subkey: "Software\Google\Chrome\{#Host}"; ValueType: string; ValueData: "{app}\chromium-host.json"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Microsoft\Edge\{#Host}"; ValueType: string; ValueData: "{app}\chromium-host.json"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\BraveSoftware\Brave-Browser\{#Host}"; ValueType: string; ValueData: "{app}\chromium-host.json"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Opera Software\{#Host}"; ValueType: string; ValueData: "{app}\chromium-host.json"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Mozilla\{#Host}"; ValueType: string; ValueData: "{app}\firefox-host.json"; Flags: uninsdeletekey
[UninstallDelete]
Type: files; Name: "{app}\chromium-host.json"
Type: files; Name: "{app}\firefox-host.json"
[Code]
procedure CurStepChanged(CurStep: TSetupStep);
var
  Prefix: String;
begin
  if CurStep = ssPostInstall then begin
    Prefix := '{"name":"com.lumen.download","description":"Lumen browser integration","type":"stdio","path":"' + ExpandConstant('{app}') + '\browser-host\Lumen.BrowserHost.exe",';
    StringChangeEx(Prefix, '\', '\\', True);
    if not SaveStringToFile(ExpandConstant('{app}\chromium-host.json'), UTF8Encode(Prefix) + '"allowed_origins":["chrome-extension://cheepcdbikjiohcclkphgaideomgdpfc/"]}',False) then RaiseException('Cannot write Chromium registration');
    if not SaveStringToFile(ExpandConstant('{app}\firefox-host.json'), UTF8Encode(Prefix) + '"allowed_extensions":["lumen@download.local"]}',False) then RaiseException('Cannot write Firefox registration');
  end;
end;
