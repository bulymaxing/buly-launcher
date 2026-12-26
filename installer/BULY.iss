; The BULY installer. It contains neither the game nor Faceoff: BULY downloads Faceoff from its page on the first start, or uses the one already on the PC.
#define Version GetEnv("BULY_VERSION")
[Setup]
AppId={{6E0B7D0A-3A5B-4B0E-9D53-27B01FBC1E27}
AppName=BULY
AppVersion={#Version}
AppVerName=BULY {#Version}
AppPublisher=BULY
DefaultDirName={sd}\BULY
AppendDefaultDirName=no
DirExistsWarning=no
UsePreviousAppDir=yes
DisableProgramGroupPage=yes
DisableDirPage=no
DisableWelcomePage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
AppMutex=Local\NHL27Tuner
UninstallFilesDir={localappdata}\BULY\uninstall
UninstallDisplayIcon={app}\BULY.exe
SetupIconFile=..\build\BULY.ico
WizardImageFile=side.bmp
WizardSmallImageFile=small.bmp
WizardStyle=modern
OutputDir=..\build
OutputBaseFilename=BULY-Setup
Compression=lzma2
SolidCompression=yes
[Messages]
WelcomeLabel2=This installs BULY {#Version}.%n%nOn the first start BULY offers to download the emulator package it runs on. If you already have it on this drive, the installer moves it with your saves and shaders into BULY's folder, where only BULY.exe is visible.%n%nYou need your own copy of the game. It is not included.
SelectDirBrowseLabel=Pick a folder, but not inside Program Files. BULY keeps everything in it.
[Tasks]
Name: desktop; Description: "Desktop shortcut"
[InstallDelete]
Type: files; Name: "{app}\NHL27-Tuner.exe"
[Files]
Source: "..\build\BULY.exe"; DestDir: "{app}"; Flags: ignoreversion
; An invite next to the installer comes along
Source: "{src}\BULY-invite.dat"; DestDir: "{app}"; Flags: external skipifsourcedoesntexist
[Icons]
Name: "{autoprograms}\BULY"; Filename: "{app}\BULY.exe"
Name: "{autodesktop}\BULY"; Filename: "{app}\BULY.exe"; Tasks: desktop
[Run]
Filename: "{app}\BULY.exe"; Description: "Start BULY"; Flags: nowait postinstall skipifsilent
[Code]
function IsFaceoff(Dir: String): Boolean;
begin
  Result := FileExists(AddBackslash(Dir) + 'Faceoff.exe') and DirExists(AddBackslash(Dir) + 'builds');
end;
function FindFaceoff(Param: String): String;
var Saved: AnsiString; Places: array of String; I: Integer;
begin
  if LoadStringFromFile(ExpandConstant('{userappdata}\NHL27-Tuner.txt'), Saved) and IsFaceoff(Trim(String(Saved))) then begin Result := RemoveBackslashUnlessRoot(Trim(String(Saved))); Exit; end;
  SetArrayLength(Places, 6);
  Places[0] := ExpandConstant('{src}'); Places[1] := 'C:\NHL'; Places[2] := 'C:\Faceoff'; Places[3] := 'D:\NHL'; Places[4] := 'D:\Faceoff'; Places[5] := ExpandConstant('{userdesktop}\Faceoff');
  for I := 0 to 5 do if IsFaceoff(Places[I]) then begin Result := Places[I]; Exit; end;
  Result := '';
end;
function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpSelectDir) and (Pos('\program files', Lowercase(WizardDirValue)) > 0) then begin
    SuppressibleMsgBox('Windows does not let programs write inside Program Files. Pick another folder, for example C:\BULY.', mbError, MB_OK, IDOK); Result := False;
  end;
end;
// A personal installer has an invite at its end: data, length (4 bytes), mark
procedure TakeInvite;
var All: AnsiString; N, L: Integer;
begin
  if not LoadStringFromFile(ExpandConstant('{srcexe}'), All) then Exit;
  L := Length(All); if (L < 100) or (Copy(All, L - 7, 8) <> 'BULYINV1') then Exit;
  N := Ord(All[L - 11]) + Ord(All[L - 10]) * 256 + Ord(All[L - 9]) * 65536;
  if (N > 0) and (N < 10000) and (Ord(All[L - 8]) = 0) then SaveStringToFile(ExpandConstant('{app}\BULY-invite.dat'), Copy(All, L - 11 - N, N), False);
end;
// Faceoff that is already on the PC is moved into BULY's folder
procedure CurStepChanged(CurStep: TSetupStep);
var Found: String; Lines: TArrayOfString; Code: Integer;
begin
  if CurStep <> ssPostInstall then Exit;
  TakeInvite;
  Found := FindFaceoff('');
  if (Found = '') or DirExists(ExpandConstant('{app}\engine')) then Exit;
  SetArrayLength(Lines, 1); Lines[0] := Found; SaveStringsToUTF8File(ExpandConstant('{userappdata}\NHL27-Tuner.txt'), Lines, False);
  WizardForm.StatusLabel.Caption := 'Tidying up...';
  Exec(ExpandConstant('{app}\BULY.exe'), '--tidy', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, Code);
end;
