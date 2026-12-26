[Setup]
AppId={{9F2F0D2C-04EC-4FCD-B6B6-7BCEFE0BD112}
AppName=TwinWire
AppPublisher=gagan-kumarr
AppVersion=0.5.1
VersionInfoVersion=0.5.1.0
AppPublisherURL=https://github.com/gagan-kumarr/TwinWire
AppUpdatesURL=https://github.com/gagan-kumarr/TwinWire/releases
DefaultDirName={localappdata}\Programs\TwinWire
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
DisableProgramGroupPage=yes
WizardStyle=modern
SetupIconFile=..\windows\TwinWire.ico
UninstallDisplayIcon={app}\TwinWire.exe
OutputDir=..\dist\release
OutputBaseFilename=TwinWire-Setup-0.5.1-x64
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=no
RestartApplications=no
AppMutex=Local\TwinWire.Audio

[Tasks]
Name: "desktop"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "..\dist\payload\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
Source: "..\dist\release\TwinWire-Android-0.5.1.apk"; DestDir: "{app}\Android"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\release\Start-Here.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\TwinWire\TwinWire"; Filename: "{app}\TwinWire.exe"
Name: "{userprograms}\TwinWire\Android installer folder"; Filename: "{app}\Android"
Name: "{userprograms}\TwinWire\Setup guide"; Filename: "{app}\Start-Here.txt"
Name: "{userdesktop}\TwinWire"; Filename: "{app}\TwinWire.exe"; Tasks: desktop

[Run]
Filename: "{app}\Start-Here.txt"; Description: "Open the setup guide"; Flags: postinstall shellexec skipifsilent unchecked
Filename: "{app}\TwinWire.exe"; Description: "Launch TwinWire"; Flags: postinstall nowait skipifsilent; Check: CablePresent

[Code]
function CablePresent(): Boolean;
var
  Root, Key, LabelText, Adapter: String;
  Names: TArrayOfString;
  I: Integer;
  State: Cardinal;
begin
  Result := False;
  Root := 'SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render';
  if not RegGetSubkeyNames(HKLM64, Root, Names) then exit;
  for I := 0 to GetArrayLength(Names)-1 do begin
    Key := Root + '\' + Names[I];
    if RegQueryDWordValue(HKLM64, Key, 'DeviceState', State) and (State = 1) then begin
      Key := Key + '\Properties';
      if RegQueryStringValue(HKLM64,Key,'{a45c254e-df1c-4efd-8020-67d146a850e0},2',LabelText)
        and RegQueryStringValue(HKLM64,Key,'{b3f8fa53-0004-438e-9003-51a46e139bfc},6',Adapter)
        and (CompareText(LabelText,'CABLE Input')=0) and (CompareText(Adapter,'VB-Audio Virtual Cable')=0) then begin
          Result := True;
          exit;
      end;
    end;
  end;
end;

procedure InitializeWizard();
var
  Page: TOutputMsgWizardPage;
  Cable, ADB: String;
begin
  if CablePresent() then Cable := 'Detected the active stereo CABLE Input.'
  else Cable := 'Not detected. Install VB-CABLE separately or enable CABLE Input before sharing. The 16-channel output alone will not work. Visit https://vb-audio.com/Cable/';
  if FileExists('C:\platform-tools\adb.exe') or FileExists(ExpandConstant('{localappdata}\Android\Sdk\platform-tools\adb.exe')) then ADB := 'Android Platform Tools detected.'
  else ADB := 'Check that adb.exe is on PATH or install Android SDK Platform Tools separately.';
  Log('VB-CABLE check - ' + Cable);
  Log(ADB);
  Page := CreateOutputMsgPage(wpWelcome,'Audio and USB requirements',
    'Setup checks your computer without changing audio devices.',
    'VB-Audio Virtual Cable' + #13#10 + Cable + #13#10#13#10 +
    'Android Debug Bridge' + #13#10 + ADB + #13#10#13#10 +
    'Setup includes the Windows runtime and Android APK. You can finish installation now and add any missing requirements later.');
end;
