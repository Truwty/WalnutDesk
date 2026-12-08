; STATUS: written without Inno Setup and without Windows; it has NOT been compiled or run. Read it before you trust it.
;
; An optional setup program for the current user (no administrator rights). scripts\package.ps1 compiles this file when Inno Setup 6 is installed, passing the names
; from Branding.props on the command line; the values below are only what is used when the file is compiled by hand, and a test checks that they agree with
; Branding.props. The program is installed under the user's own profile, a Start Menu shortcut is made, and the setup is listed under Installed apps.
;
; What it does not do: replace the Windows shell, change the logon screen, change security settings, start the desk with Windows (that is a choice inside the
; desk, in Settings), or delete the person's settings and notes when it is uninstalled (they are kept in their own folder under %LOCALAPPDATA%).

#ifndef ProductName
  #define ProductName "Walnut Desk for Windows"
#endif
#ifndef ShortName
  #define ShortName "Walnut Desk"
#endif
#ifndef ExeName
  #define ExeName "WalnutDesk"
#endif
#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef AppId
  #define AppId "{3F6A9C2E-7D41-4B58-A0E3-91C5D2B7E864}"
#endif
#ifndef Company
  #define Company "Walnut Desk contributors"
#endif
#ifndef StartupValueName
  #define StartupValueName "WalnutDesk"
#endif
#ifndef RepositoryRoot
  #define RepositoryRoot ".."
#endif
#ifndef SourceDir
  #define SourceDir RepositoryRoot + "\artifacts\publish\win-x64"
#endif

[Setup]
; the doubled opening brace is how Inno Setup writes a literal "{" in a GUID
AppId={{#AppId}
AppName={#ProductName}
AppVersion={#AppVersion}
AppPublisher={#Company}
DefaultDirName={autopf}\{#ExeName}
DefaultGroupName={#ShortName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
LicenseFile={#RepositoryRoot}\LICENSE
SetupIconFile={#RepositoryRoot}\assets\icons\WalnutDesk.ico
UninstallDisplayIcon={app}\{#ExeName}.exe
UninstallDisplayName={#ProductName}
OutputDir={#RepositoryRoot}\artifacts\package
OutputBaseFilename={#ExeName}-{#AppVersion}-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; a running desk is asked to quit by the code below (it puts folded windows back); it is never ended from outside
CloseApplications=no
RestartApplications=no

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{autoprograms}\{#ShortName}"; Filename: "{app}\{#ExeName}.exe"; Comment: "{#ProductName}"

[Registry]
; nothing is written to the Run key by this setup. This line only removes the start-with-Windows entry on uninstall, if the person had turned it on in the desk.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "{#StartupValueName}"; ValueType: none; Flags: dontcreatekey uninsdeletevalue

[Run]
Filename: "{app}\{#ExeName}.exe"; Description: "Start {#ShortName} now"; Flags: nowait postinstall skipifsilent unchecked

[UninstallRun]
; ask the desk to quit (it puts folded windows back first), then ask for any windows still held to be brought back
Filename: "{app}\{#ExeName}.exe"; Parameters: "--quit"; Flags: runhidden waituntilterminated; RunOnceId: "AskDeskToQuit"
Filename: "{app}\{#ExeName}.exe"; Parameters: "--restore-windows"; Flags: runhidden waituntilterminated; RunOnceId: "BringWindowsBack"

[Code]
// An earlier copy that is running is asked to quit (it puts folded windows back first) before its files are replaced. The program is never ended from outside: if the
// file is still in use after about fifteen seconds, the setup stops and says so.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Existing: String;
  Probe: String;
  ResultCode: Integer;
  Waited: Integer;
  Replaceable: Boolean;
begin
  Result := '';
  Existing := ExpandConstant('{app}\{#ExeName}.exe');
  Probe := Existing + '.check';
  if not FileExists(Existing) then Exit;

  Exec(Existing, '--quit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

  // the desk ends a moment after it has handed over the answer; a program file that is still running cannot be renamed
  Replaceable := False;
  Waited := 0;
  while (not Replaceable) and (Waited < 60) do
  begin
    if RenameFile(Existing, Probe) then
    begin
      RenameFile(Probe, Existing);
      Replaceable := True;
    end
    else
    begin
      Sleep(250);
      Waited := Waited + 1;
    end;
  end;
  if not Replaceable then
    Result := 'The desk is still running. Use its tray icon, then Quit, and run this setup again.';
end;
