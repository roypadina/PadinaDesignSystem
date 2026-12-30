; Define the app values before including this file. AppId is a GUID including braces.
; build-setup.ps1 passes SourceDir from its -Source parameter.
; SettingsFiles is a semicolon-separated list of paths relative to DataDir.
; AppIcon is the app's .ico file, relative to the app's script.
#ifndef AppIcon
  #error Define AppIcon, the .ico file of the app.
#endif
#ifndef AppFolder
  #define AppFolder AppSlug
#endif
; The file is <SetupName>-Setup.exe. No spaces: GitHub changes them in the name of a download.
#ifndef SetupName
  #define SetupName AppFolder
#endif
#ifndef DataDir
  #define DataDir "{localappdata}\" + AppName
#endif
#ifndef SettingsFiles
  #define SettingsFiles ""
#endif

; Optional: LogDir is a second folder that belongs to the app alone, for an app with its logs outside DataDir.
; It goes with "delete everything", like DataDir.
#ifndef LogDir
  #define LogDir ""
#endif

; Optional: FirstFolder is the subfolder of SourceDir to install first, for a file that other programs start at any moment.

#define EscapedAppId StringChange(AppId, "{", "{{")
#define PascalText(str S) StringChange(S, "'", "''")
#define SourceExe AddBackslash(SourceDir) + AppExe
#define FixedVersion GetVersionNumbersString(SourceExe)
#if FixedVersion == ""
  #error AppExe must have a file version.
#endif
#define AppVersion Copy(FixedVersion, Len(FixedVersion) - 1) == ".0" ? Copy(FixedVersion, 1, Len(FixedVersion) - 2) : FixedVersion

[Setup]
AppId={#EscapedAppId}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#Publisher}
AppPublisherURL={#RepoUrl}
AppSupportURL={#RepoUrl}
AppUpdatesURL={#RepoUrl}
DefaultDirName={localappdata}\Programs\{#AppFolder}
DefaultGroupName={#AppName}
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#AppExe}
WizardStyle=modern dynamic
SetupIconFile={#AppIcon}
#ifdef IconPictures
; The icon again, in the corner of the window and on the last page. build-setup.ps1 makes the pictures.
WizardSmallImageFile={#IconPictures}\small-*.png
WizardSmallImageFileDynamicDark={#IconPictures}\small-*.png
WizardImageFile={#IconPictures}\large-*.png
WizardImageFileDynamicDark={#IconPictures}\large-*.png
#endif
PrivilegesRequired=lowest
; The app that setup starts would inherit this guard and could not follow the user's own junctions. Setup needs no guard: it has only the user's rights, and CheckPath refuses links.
RedirectionGuard=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; The PROCESSENTRY32W declaration below uses the x86 layout.
SetupArchitecture=x86
MinVersion=10.0.22000
SetupMutex=Global\PadinaSetup-{#AppSlug}
CloseApplications=no
RestartApplications=no
RestartIfNeededByRun=no
UninstallLogMode=overwrite
SetupLogging=yes
UninstallLogging=yes
DisableStartupPrompt=yes
DisableWelcomePage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyMemo=yes
UsePreviousTasks=no
OutputBaseFilename={#SetupName}-Setup
VersionInfoVersion={#FixedVersion}
#ifdef PadinaSign
SignTool=Padina
SignedUninstaller=yes
#endif

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "usage"; Description: "Send anonymous usage data once a day"; Flags: checkablealone; Check: AskUsage

[Files]
#ifdef FirstFolder
Source: "{#SourceDir}\{#FirstFolder}\*"; DestDir: "{app}\{#FirstFolder}"; Flags: ignoreversion recursesubdirs createallsubdirs; AfterInstall: CheckCopiedFile
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "\{#FirstFolder}\*"; Flags: ignoreversion recursesubdirs createallsubdirs; AfterInstall: CheckCopiedFile
#else
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; AfterInstall: CheckCopiedFile
#endif
#ifdef PadinaTestLateCopy
Source: "{#SourceExe}"; DestDir: "{app}"; DestName: "late-copy.test"; Flags: ignoreversion; BeforeInstall: BlockLastCopy; AfterInstall: CheckCopiedFile
#endif

[UninstallDelete]
Type: files; Name: "{userprograms}\{#AppName}.lnk"

[Run]
Filename: "{app}\{#AppExe}"; Description: "Open {#AppName}"; Flags: nowait postinstall skipifsilent runasoriginaluser; Check: OfferOpen

[Code]
const
  UninstallRoot = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\';
  UninstallKey = UninstallRoot + '{#AppId}_is1';
  RunOnceKey = 'Software\Microsoft\Windows\CurrentVersion\RunOnce';
  BackupMark = 'padina-setup.backup'; { In every backup folder: the number at the end of the folder's name. }
  RepeatName = '!{#PascalText(AppSlug)}-setup';
  DataLeftName = '!{#PascalText(AppSlug)}-data'; { What "delete everything" could not remove, see RemoveData. }
  LogsLeftName = '!{#PascalText(AppSlug)}-logs';
  TransactionMutex = 'Global\PadinaSetup-{#PascalText(AppSlug)}-transaction';
  FileNotFound = 2;
  PathNotFound = 3;
  DirectoryAttribute = $10;
  ReparseAttribute = $400;
  InvalidAttributes = $FFFFFFFF;
  WaitSignaled = 0;
  WaitTimedOut = 258;
  TimeoutExit = 20;
  InstallFailedExit = 21;
  CurrentUserKey = $80000001;
  ReadKey = $20119;
  AllOfKey = $F013F; { RegCopyTree refuses a target that is only open for writing. }

type
  TProcessEntry = record
    Size, Usage, ProcessId, Heap, ModuleId, Threads, ParentId: Cardinal;
    Priority: Integer;
    Flags: Cardinal;
    Image: array[0..259] of Char;
  end;

  TStartupInfo = record
    Size, Reserved, Desktop, Title, X, Y, XSize, YSize: Cardinal;
    XChars, YChars, Fill, Flags: Cardinal;
    ShowWindow, ReservedSize: Word;
    ReservedBytes, StdInput, StdOutput, StdError: Cardinal;
  end;

  TProcessInfo = record
    Process, Thread, ProcessId, ThreadId: Cardinal;
  end;

function GetTickCount64: Int64;
  external 'GetTickCount64@kernel32.dll stdcall';
function GetAttributes(Path: string): Cardinal;
  external 'GetFileAttributesW@kernel32.dll stdcall';
function CreateSnapshot(Flags, ProcessId: Cardinal): THandle;
  external 'CreateToolhelp32Snapshot@kernel32.dll stdcall';
function FirstProcess(Snapshot: THandle; var Entry: TProcessEntry): BOOL;
  external 'Process32FirstW@kernel32.dll stdcall';
function NextProcess(Snapshot: THandle; var Entry: TProcessEntry): BOOL;
  external 'Process32NextW@kernel32.dll stdcall';
function OpenProcess(Access: Cardinal; Inherit: BOOL; ProcessId: Cardinal): THandle;
  external 'OpenProcess@kernel32.dll stdcall';
function ProcessImage(Process: THandle; Flags: Cardinal; Path: string; var Size: Cardinal): BOOL;
  external 'QueryFullProcessImageNameW@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): BOOL;
  external 'CloseHandle@kernel32.dll stdcall';
function ClaimMutex(Security: Cardinal; Owned: BOOL; Name: string): THandle;
  external 'CreateMutexW@kernel32.dll stdcall';
function WaitForSingleObject(Handle: THandle; Milliseconds: Cardinal): Cardinal;
  external 'WaitForSingleObject@kernel32.dll stdcall';
function GetExitCodeProcess(Handle: THandle; var Code: Cardinal): BOOL;
  external 'GetExitCodeProcess@kernel32.dll stdcall';
function CreateProcess(Name, Command: string; ProcessSecurity, ThreadSecurity: Cardinal;
  Inherit: BOOL; Flags, Environment: Cardinal; WorkingDir: string; var Startup: TStartupInfo;
  var Info: TProcessInfo): BOOL;
  external 'CreateProcessW@kernel32.dll stdcall';
function CurrentProcessId: Cardinal;
  external 'GetCurrentProcessId@kernel32.dll stdcall';
function SessionOf(ProcessId: Cardinal; var Session: Cardinal): BOOL;
  external 'ProcessIdToSessionId@kernel32.dll stdcall';
function CurrentProcess: THandle;
  external 'GetCurrentProcess@kernel32.dll stdcall';
function OpenProcessToken(Process: THandle; Rights: Cardinal; var Token: THandle): BOOL;
  external 'OpenProcessToken@advapi32.dll stdcall';
function TokenInformation(Token: THandle; Kind: Integer; var Value: Cardinal; Size: Cardinal;
  var Returned: Cardinal): BOOL;
  external 'GetTokenInformation@advapi32.dll stdcall';
function CreateProcessWithToken(Token: THandle; LogonFlags: Cardinal; Name, Command: string;
  Flags, Environment: Cardinal; WorkingDir: string; var Startup: TStartupInfo; var Info: TProcessInfo): BOOL;
  external 'CreateProcessWithTokenW@advapi32.dll stdcall';
procedure ExitProcess(Code: Cardinal);
  external 'ExitProcess@kernel32.dll stdcall';
function OpenKey(Key: Cardinal; Name: string; Options, Access: Cardinal; var Handle: Cardinal): Integer;
  external 'RegOpenKeyExW@advapi32.dll stdcall';
function CreateKey(Key: Cardinal; Name: string; Reserved, KeyClass, Options, Access, Security: Cardinal;
  var Handle, Disposition: Cardinal): Integer;
  external 'RegCreateKeyExW@advapi32.dll stdcall';
function CopyKey(Source, Subkey, Destination: Cardinal): Integer;
  external 'RegCopyTreeW@advapi32.dll stdcall';
function CloseKey(Key: Cardinal): Integer;
  external 'RegCloseKey@advapi32.dll stdcall';

var
  InstallDir, ExePath, DataPath, LogPath, Shortcut, Backup, BackupNumber, OldVersion, RegistryCopy: string;
  Moved: TStringList;
  Transaction: THandle;
  Settings: TArrayOfString;
  UsageNote: TNewStaticText;
  FailureText, CopyError: string;
  ExistingApp, UpdateMode, CopyStarted, Committed, WriteUsage, UsageTouched, RegistrySaved, ShortcutSaved: Boolean;
  DeleteData, UninstallMoved, RestoreIncomplete, UnqueuedFiles: Boolean;
  Interrupted, AppEnded, AppRan, Registered, NewVersionRan: Boolean;
  FailureCode, SetAside: Integer;

function Argument(Name: string): string;
var
  I: Integer;
  Prefix, Arg: string;
begin
  Prefix := '/' + Name + '=';
  Result := '';
  for I := 1 to ParamCount do begin
    Arg := ParamStr(I);
    if CompareText(Copy(Arg, 1, Length(Prefix)), Prefix) = 0 then
      Result := Copy(Arg, Length(Prefix) + 1, Length(Arg));
  end;
end;

function Seconds(Name: string; Default: Integer): Integer;
begin
  Result := StrToIntDef(Argument(Name), Default);
  if (Result < 1) or (Result > Default) then Result := Default;
end;

function SamePath(A, B: string): Boolean;
begin
  Result := CompareText(A, B) = 0;
end;

function Under(Path, Parent: string): Boolean;
begin
  Parent := AddBackslash(Parent);
  Result := SamePath(Copy(Path, 1, Length(Parent)), Parent);
end;

function Attributes(Path: string): Cardinal;
var
  Code: Integer;
begin
  Result := GetAttributes(Path);
  if Result = InvalidAttributes then begin
    Code := DLLGetLastError;
    if (Code <> FileNotFound) and (Code <> PathNotFound) then
      RaiseException('Cannot inspect "' + Path + '". Windows error ' + IntToStr(Code) + '.');
  end;
end;

procedure CheckPath(Path: string);
var
  Attr: Cardinal;
  Parent: string;
begin
  while Path <> '' do begin
    Attr := Attributes(Path);
    if (Attr <> InvalidAttributes) and (Attr and ReparseAttribute <> 0) then
      RaiseException('Cannot use a linked path: "' + Path + '".');
    Parent := ExtractFileDir(Path);
    if SamePath(Parent, Path) then Break;
    Path := Parent;
  end;
end;

{ Uninstalling can delete such a folder as a whole, so it must be one that Windows and other programs do not share. }
function OwnFolder(Configured: string): string;
var
  Parent: string;
begin
  Configured := RemoveBackslashUnlessRoot(ExpandConstant(Configured));
  Result := ExpandFileName(Configured);
  Parent := ExtractFileDir(Result);
  if not SamePath(Configured, Result) or SamePath(Result, ExpandConstant('{localappdata}\Programs')) or
     not (SamePath(Parent, ExpandConstant('{localappdata}')) or SamePath(Parent, ExpandConstant('{userappdata}'))) then
    RaiseException('The data folder must be a folder of its own directly under the local or roaming application data.');
end;

procedure SetPaths;
var
  Programs, Entry: string;
  I: Integer;
begin
  InstallDir := RemoveBackslashUnlessRoot(ExpandFileName(ExpandConstant('{app}')));
  Programs := ExpandConstant('{localappdata}\Programs');
  if not Under(InstallDir, Programs) then
    RaiseException('Choose a program folder under "' + Programs + '".');
  DataPath := OwnFolder('{#PascalText(DataDir)}');
  { Not checked for links: nothing is written there, and removing a link leaves what it points to. }
  if '{#PascalText(LogDir)}' <> '' then LogPath := OwnFolder('{#PascalText(LogDir)}');
  ExePath := InstallDir + '\{#PascalText(AppExe)}';
  Shortcut := ExpandConstant('{userprograms}\{#PascalText(AppName)}.lnk');
  CheckPath(InstallDir);
  CheckPath(ExePath);
  CheckPath(DataPath);
  CheckPath(Shortcut);
  Settings := StringSplit('{#PascalText(SettingsFiles)}', [';'], stExcludeEmpty);
  for I := 0 to GetArrayLength(Settings) - 1 do begin
    Entry := Trim(Settings[I]);
    if (Entry = '') or (Entry[1] = '\') or (Pos(':', Entry) <> 0) or
       not SamePath(DataPath + '\' + Entry, ExpandFileName(DataPath + '\' + Entry)) then
      RaiseException('Invalid relative settings path: "' + Entry + '".');
    Settings[I] := Entry;
    CheckPath(DataPath + '\' + Entry);
  end;
end;

function HasEntries(Path: string): Boolean;
var
  Entry: TFindRec;
begin
  Result := False;
  if not FindFirst(Path + '\*', Entry) then Exit;
  try
    repeat
      if (Entry.Name <> '.') and (Entry.Name <> '..') then begin
        Result := True;
        Exit;
      end;
    until not FindNext(Entry);
  finally
    FindClose(Entry);
  end;
end;

function InstalledVersion: string;
var
  Major, Minor, Patch, Build: Word;
begin
  Result := 'none'; { A damaged program must not stop its own repair. }
  if not GetVersionComponents(ExePath, Major, Minor, Patch, Build) then Exit;
  Result := IntToStr(Major) + '.' + IntToStr(Minor) + '.' + IntToStr(Patch);
  if Build <> 0 then Result := Result + '.' + IntToStr(Build);
end;

function ProcessUsesExe(Id: Cardinal): Boolean;
var
  Process: THandle;
  Size: Cardinal;
  ImagePath: string;
begin
  Result := False;
  Process := OpenProcess($101000, False, Id); { SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION }
  if Process = 0 then begin
    { It has already ended, or it is another user's program: their copy is not in this user's folder. }
    if (DLLGetLastError = 87) or (DLLGetLastError = 5) then Exit;
    RaiseException('Cannot check the image of process ' + IntToStr(Id) + '.');
  end;
  try
    Size := 32768;
    ImagePath := StringOfChar(#0, Size);
    if ProcessImage(Process, 0, ImagePath, Size) then
      Result := SamePath(Copy(ImagePath, 1, Size), ExePath) or
        ((Backup <> '') and SamePath(Copy(ImagePath, 1, Size), Backup + '\program\{#PascalText(AppExe)}'))
    { A program that is ending loses its image a moment before it is gone. }
    else if WaitForSingleObject(Process, 5000) <> WaitSignaled then
      RaiseException('Cannot read the image of process ' + IntToStr(Id) + '.');
  finally
    CloseHandle(Process);
  end;
end;

function InOtherSession(Id: Cardinal): Boolean;
var
  Mine, Other: Cardinal;
begin
  Result := False;
  if SessionOf(CurrentProcessId, Mine) then
    if SessionOf(Id, Other) then Result := Mine <> Other;
end;

{ The process of a running copy, or 0. Elsewhere: only one in another Windows session of this user. }
function RunningApp(Elsewhere: Boolean): Cardinal;
var
  Snapshot: THandle;
  Entry: TProcessEntry;
  Image: string;
  I: Integer;
begin
  Result := 0;
  Snapshot := CreateSnapshot(2, 0); { TH32CS_SNAPPROCESS }
  if Snapshot = THandle($FFFFFFFF) then RaiseException('Cannot list running programs.');
  try
    Entry.Size := SizeOf(Entry);
    if not FirstProcess(Snapshot, Entry) then RaiseException('Cannot list running programs.');
    repeat
      Image := '';
      for I := 0 to 259 do begin
        if Entry.Image[I] = #0 then Break;
        Image := Image + Entry.Image[I];
      end;
      if SamePath(Image, '{#PascalText(AppExe)}') and ProcessUsesExe(Entry.ProcessId) and
         (not Elsewhere or InOtherSession(Entry.ProcessId)) then begin
        Result := Entry.ProcessId;
        Exit;
      end;
    until not NextProcess(Snapshot, Entry);
    if DLLGetLastError <> 18 then RaiseException('Cannot finish listing running programs.');
  finally
    CloseHandle(Snapshot);
  end;
end;

function AppIsRunning: Boolean;
begin
  Result := RunningApp(False) <> 0;
#ifdef AppMutex
  if not Result then Result := CheckForMutexes('{#PascalText(AppMutex)}');
#endif
end;

{ --quit reaches only the copy in our own session. Say so at once, before the app here ends for nothing. }
procedure CheckOtherSessions;
begin
  if RunningApp(True) <> 0 then
    RaiseException('{#PascalText(AppName)} is also open in another Windows session of yours. Quit it there and try again.');
end;

procedure StartApp(Params: string);
var
  Code: Integer;
begin
  Log('Starting "' + ExePath + '" ' + Params);
  if not ExecAsOriginalUser(ExePath, Params, InstallDir, SW_SHOWNORMAL, ewNoWait, Code) then
    RaiseException('Cannot start {#PascalText(AppName)}. Windows error ' + IntToStr(Code) + '.');
end;

function WaitForApp(QuitFirst: Boolean; WaitPid, Limit: Integer): Boolean;
var
  Deadline: Int64;
  Process: THandle;
  State: Cardinal;
  Code: Integer;
begin
  Deadline := GetTickCount64 + Int64(Limit) * 1000;
  Process := 0;
  try
    if WaitPid > 0 then begin
      Process := OpenProcess($100000, False, WaitPid); { SYNCHRONIZE }
      if (Process = 0) and (DLLGetLastError <> 87) then
        RaiseException('Cannot wait for process ' + IntToStr(WaitPid) + '.');
    end;
    if QuitFirst and AppIsRunning then begin
      Log('Closing {#PascalText(AppName)}' + #8230);
      if IsUninstaller then begin
        if not UninstallSilent then begin
          UninstallProgressForm.StatusLabel.Caption := 'Closing {#PascalText(AppName)}' + #8230;
          UninstallProgressForm.Update;
        end;
        { ExecAsOriginalUser is available to Setup only. Uninstall uses its per-user token. }
        if not Exec(ExePath, '--quit', InstallDir, SW_HIDE, ewNoWait, Code) then
          RaiseException('Cannot ask {#PascalText(AppName)} to quit.');
      end else begin
        WizardForm.PreparingLabel.Caption := 'Closing {#PascalText(AppName)}' + #8230;
        WizardForm.PreparingLabel.Visible := True;
        WizardForm.Update;
        StartApp('--quit');
      end;
    end;
    Log('Waiting up to ' + IntToStr(Limit) + ' seconds for {#PascalText(AppName)} and the requested process.');
    repeat
      State := WaitSignaled;
      if Process <> 0 then State := WaitForSingleObject(Process, 0);
      if (State <> WaitSignaled) and (State <> WaitTimedOut) then
        RaiseException('Cannot wait for the requested process.');
      Result := (State = WaitSignaled) and not AppIsRunning;
      if Result then Exit;
      Sleep(100);
    until GetTickCount64 >= Deadline;
  finally
    if Process <> 0 then CloseHandle(Process);
  end;
end;

function LimitedUserToken: THandle;
var
  Token: THandle;
  Elevation, Linked, Returned: Cardinal;
begin
  Result := 0;
  if not IsAdmin then Exit;
  if not OpenProcessToken(CurrentProcess, 8, Token) then { TOKEN_QUERY }
    RaiseException('Cannot inspect the current Windows user token.');
  try
    if not TokenInformation(Token, 18, Elevation, SizeOf(Elevation), Returned) then
      RaiseException('Cannot inspect the current Windows elevation level.');
    if Elevation = 2 then begin { TokenElevationTypeFull }
      if not TokenInformation(Token, 19, Linked, SizeOf(Linked), Returned) then
        RaiseException('Cannot open the normal Windows user token.');
      Result := Linked;
    end;
  finally
    CloseHandle(Token);
  end;
end;

function RunAndWatch(Params: string; Limit: Integer; Hidden: Boolean): Boolean;
var
  Startup: TStartupInfo;
  Info: TProcessInfo;
  Code, State, Other: Cardinal;
  Command: string;
  Token, Process: THandle;
  Started: Boolean;
  Deadline, Left: Int64;
begin
  Startup.Size := SizeOf(Startup);
  if Hidden then Startup.Flags := 1; { STARTF_USESHOWWINDOW, SW_HIDE }
  Command := '"' + ExePath + '" ' + Params;
  Log('Starting ' + Command + ' and watching for ' + IntToStr(Limit) + ' seconds.');
  { Keep the child handle so an immediate exit cannot be mistaken for a live process.
    An explicitly elevated launch uses the same user's limited token when one exists. }
  Token := LimitedUserToken;
  try
    if Token = 0 then
      Started := CreateProcess(ExePath, Command, 0, 0, False, 0, 0, InstallDir, Startup, Info)
    else
      Started := CreateProcessWithToken(Token, 0, ExePath, Command, 0, 0, InstallDir, Startup, Info);
    if not Started then
      RaiseException('Cannot start {#PascalText(AppName)}. Windows error ' + IntToStr(DLLGetLastError) + '.');
  finally
    if Token <> 0 then CloseHandle(Token);
  end;
  CloseHandle(Info.Thread);
  Process := Info.Process;
  Deadline := GetTickCount64 + Int64(Limit) * 1000;
  repeat
    try
      Left := Deadline - GetTickCount64;
      if Left < 0 then Left := 0;
      State := WaitForSingleObject(Process, Left);
      if State = WaitTimedOut then begin
        Log('Program is still running after the watch.');
        Result := not Hidden;
        Exit;
      end;
      if State = WaitSignaled then
        if not GetExitCodeProcess(Process, Code) then State := WaitTimedOut;
      if State <> WaitSignaled then
        RaiseException('Cannot read the exit code from {#PascalText(AppName)}.');
      Log('Program ended with exit code ' + IntToStr(Code) + '.');
      Result := Code = 0;
    finally
      CloseHandle(Process);
    end;
    if not Result or Hidden then Exit;
    { The user may have opened the program a moment earlier. Then ours only told that copy and ended: watch that one. }
    Other := RunningApp(False);
    if Other = 0 then Exit;
    Process := OpenProcess($101000, False, Other); { SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION }
    if Process <> 0 then Log('Another copy took over. Watching process ' + IntToStr(Other) + '.');
  until Process = 0;
end;

procedure RequireDirectory(Path: string);
begin
  CheckPath(Path);
  if not ForceDirectories(Path) then RaiseException('Cannot create "' + Path + '".');
end;

function MoveWithRetry(Source, Destination: string): Boolean;
var
  Deadline: Int64;
begin
  Deadline := GetTickCount64 + 10000;
  repeat
    CheckPath(Source);
    CheckPath(Destination);
    Result := RenameFile(Source, Destination);
    if Result then begin
      Log('Moved "' + Source + '" to "' + Destination + '".');
      Exit;
    end;
    Sleep(100);
  until GetTickCount64 >= Deadline;
  Log('Cannot move "' + Source + '" to "' + Destination + '".');
end;

function CopyWithRetry(Source, Destination: string): Boolean;
var
  Deadline: Int64;
begin
  Deadline := GetTickCount64 + 10000;
  repeat
    CheckPath(Source);
    CheckPath(Destination);
    Result := CopyFile(Source, Destination, False);
    if Result then Exit;
    Sleep(100);
  until GetTickCount64 >= Deadline;
  Log('Cannot copy "' + Source + '" to "' + Destination + '".');
end;

function RemoveTree(Path: string): Boolean;
var
  Attr: Cardinal;
  Entry: TFindRec;
begin
  CheckPath(ExtractFileDir(Path));
  Attr := Attributes(Path);
  Result := True;
  if Attr = InvalidAttributes then Exit;
  if Attr and DirectoryAttribute = 0 then
    Result := DeleteFile(Path)
  else begin
    if (Attr and ReparseAttribute = 0) and FindFirst(Path + '\*', Entry) then begin
      try
        repeat
          if (Entry.Name <> '.') and (Entry.Name <> '..') then
            if not RemoveTree(Path + '\' + Entry.Name) then Result := False;
        until not FindNext(Entry);
      finally
        FindClose(Entry);
      end;
    end;
    if not RemoveDir(Path) then Result := False;
  end;
  if not Result then Log('Could not remove "' + Path + '".');
end;

{ A folder of the user's own can have a name like a backup's, or be a copy of one. Only what setup made itself may go. }
function IsBackup(Entry: TFindRec): Boolean;
var
  Prefix, Ending: string;
  Number: AnsiString;
begin
  Prefix := ExtractFileName(InstallDir) + '.old-';
  Result := (Entry.Attributes and DirectoryAttribute <> 0) and (Entry.Attributes and ReparseAttribute = 0) and
    SamePath(Copy(Entry.Name, 1, Length(Prefix)), Prefix) and
    LoadStringFromFile(ExtractFileDir(InstallDir) + '\' + Entry.Name + '\' + BackupMark, Number) and (Number <> '');
  if not Result then Exit;
  Ending := '-' + String(Number);
  Result := Copy(Entry.Name, Length(Entry.Name) - Length(Ending) + 1, Length(Ending)) = Ending;
end;

{ The mark goes last: what cannot be removed now is still known as a backup later. }
function RemoveBackup(Path: string): Boolean;
var
  Entry: TFindRec;
begin
  Result := True;
  if FindFirst(Path + '\*', Entry) then begin
    try
      repeat
        if (Entry.Name <> '.') and (Entry.Name <> '..') and (Entry.Name <> BackupMark) then
          if not RemoveTree(Path + '\' + Entry.Name) then Result := False;
      until not FindNext(Entry);
    finally
      FindClose(Entry);
    end;
  end;
  if Result then Result := RemoveTree(Path);
end;

procedure MakeBackup(Version: string);
var
  I: Integer;
  Stamp: string;
begin
  Stamp := GetDateTimeString('yyyymmddhhnnsszzz', #0, #0);
  I := 0;
  repeat
    I := I + 1;
    BackupNumber := Stamp + IntToStr(I);
    Backup := InstallDir + '.old-' + Version + '-' + BackupNumber;
  until Attributes(Backup) = InvalidAttributes;
  RequireDirectory(Backup);
  if not SaveStringToFile(Backup + '\' + BackupMark, BackupNumber, False) or
     not SaveStringToFile(Backup + '\restore.pending', '', False) then
    RaiseException('Cannot mark the backup folder.');
  Moved := TStringList.Create;
  Log('Backup folder: "' + Backup + '".');
end;

function KeepForUninstaller(Path: string): Boolean;
var
  Uninstaller: string;
begin
  Result := False;
  if not IsUninstaller then Exit;
  Uninstaller := ExpandConstant('{uninstallexe}');
  Result := SamePath(Path, Uninstaller) or SamePath(Path, ChangeFileExt(Uninstaller, '.dat')) or
    SamePath(Path, ChangeFileExt(Uninstaller, '.msg'));
end;

procedure CollectProgram(Relative: string; Files: TStringList);
var
  Folder, Item: string;
  Entry: TFindRec;
begin
  Folder := InstallDir + Relative;
  CheckPath(Folder);
  RequireDirectory(Backup + '\program' + Relative);
  if not FindFirst(Folder + '\*', Entry) then Exit;
  try
    repeat
      if (Entry.Name <> '.') and (Entry.Name <> '..') then begin
        Item := Relative + '\' + Entry.Name;
        if KeepForUninstaller(InstallDir + Item) then Continue;
        if Entry.Attributes and ReparseAttribute <> 0 then
          RaiseException('Unexpected link in the program folder: "' + InstallDir + Item + '".');
        if Entry.Attributes and DirectoryAttribute <> 0 then
          CollectProgram(Item, Files)
        else Files.Add(Item);
      end;
    until not FindNext(Entry);
  finally
    FindClose(Entry);
  end;
end;

procedure MoveProgram;
var
  Files: TStringList;
  I: Integer;
  Item: string;
begin
  Files := TStringList.Create;
  try
    CollectProgram('', Files);
    { The program itself goes first: from then on nobody can start it. }
    I := Files.IndexOf('\{#PascalText(AppExe)}');
    if I > 0 then begin
      Files.Delete(I);
      Files.Insert(0, '\{#PascalText(AppExe)}');
    end;
    for I := 0 to Files.Count - 1 do begin
      Item := Files[I];
      if not MoveWithRetry(InstallDir + Item, Backup + '\program' + Item) then
        RaiseException('Cannot move "' + InstallDir + Item + '". Close programs using it and try again.');
      Moved.Add(Item);
      if (I = 0) and AppIsRunning then
        RaiseException('{#PascalText(AppName)} was opened again. Close it and try again.');
    end;
  finally
    Files.Free;
  end;
end;

procedure RestoreDirectories(FromDir, ToDir: string);
var
  Entry: TFindRec;
begin
  CheckPath(FromDir);
  RequireDirectory(ToDir);
  if not FindFirst(FromDir + '\*', Entry) then Exit;
  try
    repeat
      if (Entry.Name <> '.') and (Entry.Name <> '..') and
         (Entry.Attributes and DirectoryAttribute <> 0) then
        RestoreDirectories(FromDir + '\' + Entry.Name, ToDir + '\' + Entry.Name);
    until not FindNext(Entry);
  finally
    FindClose(Entry);
  end;
end;

function RestoreProgram: Boolean;
var
  I: Integer;
begin
  Result := True;
  if Moved = nil then Exit;
  if DirExists(Backup + '\program') then RestoreDirectories(Backup + '\program', InstallDir);
  for I := Moved.Count - 1 downto 0 do
    if not MoveWithRetry(Backup + '\program' + Moved[I], InstallDir + Moved[I]) then Result := False;
end;

procedure CopyRegistration(SourceKey, DestKey: string; Volatile: Boolean);
var
  Source, Destination, Disposition, Options: Cardinal;
  Code: Integer;
begin
  Code := OpenKey(CurrentUserKey, SourceKey, 0, ReadKey, Source);
  if Code <> 0 then RaiseException('Cannot read the Installed apps entry. Windows error ' + IntToStr(Code) + '.');
  try
    Options := 0;
    if Volatile then Options := 1;
    Code := CreateKey(CurrentUserKey, DestKey, 0, 0, Options, AllOfKey, 0, Destination, Disposition);
    if Code = 0 then begin
      try
        Code := CopyKey(Source, 0, Destination);
      finally
        CloseKey(Destination);
      end;
    end;
    if Code <> 0 then RaiseException('Cannot copy the Installed apps entry. Windows error ' + IntToStr(Code) + '.');
  finally
    CloseKey(Source);
  end;
end;

procedure SaveState;
var
  I: Integer;
  Target: string;
begin
  RegistryCopy := 'Software\PadinaSetup-{#AppId}-' + BackupNumber;
  if RegKeyExists(HKCU64, UninstallKey) then CopyRegistration(UninstallKey, RegistryCopy, True);
  RegistrySaved := True;
  if FileExists(Shortcut) and not CopyWithRetry(Shortcut, Backup + '\shortcut.lnk') then
    RaiseException('Cannot back up the Start menu shortcut.');
  ShortcutSaved := True;
  for I := 0 to GetArrayLength(Settings) - 1 do
    if FileExists(DataPath + '\' + Settings[I]) then begin
      Target := Backup + '\settings\' + Settings[I];
      RequireDirectory(ExtractFileDir(Target));
      if not CopyWithRetry(DataPath + '\' + Settings[I], Target) then
        RaiseException('Cannot back up "' + Settings[I] + '".');
    end;
end;

procedure RestoreRegistration;
var
  Deadline: Int64;
  Restored: Boolean;
begin
  if RegistrySaved then begin
    if RegKeyExists(HKCU64, UninstallKey) and not RegDeleteKeyIncludingSubkeys(HKCU64, UninstallKey) then
      RaiseException('Cannot remove the new Installed apps entry.');
    if RegKeyExists(HKCU64, RegistryCopy) then CopyRegistration(RegistryCopy, UninstallKey, False);
  end;
  if not ShortcutSaved then Exit;
  RequireDirectory(ExtractFileDir(Shortcut));
  if FileExists(Backup + '\shortcut.lnk') then
    Restored := CopyWithRetry(Backup + '\shortcut.lnk', Shortcut)
  else begin
    Deadline := GetTickCount64 + 10000;
    repeat
      CheckPath(Shortcut);
      Restored := (Attributes(Shortcut) = InvalidAttributes) or DeleteFile(Shortcut);
      if not Restored then Sleep(100);
    until Restored or (GetTickCount64 >= Deadline);
  end;
  if not Restored then RaiseException('Cannot restore the Start menu shortcut.');
end;

procedure InstallShortcut;
var
  Deadline: Int64;
  LastError: string;
begin
  RequireDirectory(ExtractFileDir(Shortcut));
  Deadline := GetTickCount64 + 10000;
  repeat
    CheckPath(Shortcut);
    try
      CreateShellLink(Shortcut, '{#PascalText(AppName)}', ExePath, '', InstallDir, '', 0, SW_SHOWNORMAL);
      Exit;
    except
      LastError := GetExceptionMessage;
    end;
    Sleep(100);
  until GetTickCount64 >= Deadline;
  RaiseException('Cannot install the Start menu shortcut. ' + LastError);
end;

procedure RestoreSettings;
var
  I: Integer;
  Source, Target: string;
begin
  { Before the new version ran, only programs that are still open can have written them. }
  if NewVersionRan then for I := 0 to GetArrayLength(Settings) - 1 do begin
    Source := Backup + '\settings\' + Settings[I];
    Target := DataPath + '\' + Settings[I];
    CheckPath(Target);
    if FileExists(Source) then begin
      RequireDirectory(ExtractFileDir(Target));
      if not CopyWithRetry(Source, Target) then RaiseException('Cannot restore "' + Target + '".');
    end else if (Attributes(Target) <> InvalidAttributes) and not DeleteFile(Target) then
      RaiseException('Cannot remove the new settings file "' + Target + '".');
  end;
  if UsageTouched and not RemoveTree(DataPath + '\setup.json') then
    RaiseException('Cannot remove the new usage data choice.');
end;

procedure DiscardBackup;
begin
  if Backup = '' then Exit;
  try
    CheckPath(Backup);
    if FileExists(Backup + '\restore.pending') then DeleteFile(Backup + '\restore.pending');
    RemoveBackup(Backup);
  except
    Log('Cannot clean up "' + Backup + '". ' + GetExceptionMessage);
  end;
end;

{ A new file that is in use cannot be deleted, but it can be moved out of the way like an old one. }
function MoveAside(Folder: string): Boolean;
var
  Entry: TFindRec;
  Path: string;
begin
  Result := True;
  CheckPath(Folder);
  if not FindFirst(Folder + '\*', Entry) then Exit;
  try
    repeat
      if (Entry.Name = '.') or (Entry.Name = '..') then Continue;
      Path := Folder + '\' + Entry.Name;
      if Entry.Attributes and DirectoryAttribute <> 0 then begin
        if not MoveAside(Path) then Result := False;
      end else begin
        SetAside := SetAside + 1;
        if not MoveWithRetry(Path, Backup + '\new-' + IntToStr(SetAside)) then Result := False;
      end;
    until not FindNext(Entry);
  finally
    FindClose(Entry);
  end;
end;

procedure RemoveNewProgram;
begin
  if RemoveTree(InstallDir) or not HasEntries(InstallDir) then Exit;
  { Empty folders may stay: the old version has the same ones. }
  if not MoveAside(InstallDir) then RaiseException('Some of the new program files could not be removed.');
end;

procedure RestartOldApp;
var
  Params: string;
  Code: Integer;
begin
  if UpdateMode then begin
    Params := '--update-failed {#AppVersion}';
    if Argument('BACKGROUND') = '1' then Params := Params + ' --background';
  end else if AppRan then Params := '--background';
  if not IsUninstaller then StartApp(Params)
  else if not Exec(ExePath, Params, InstallDir, SW_SHOWNORMAL, ewNoWait, Code) then
    RaiseException('Cannot restart {#PascalText(AppName)}.');
end;

procedure RollBack;
var
  MessageText: string;
begin
  Log('Restoring the previous installation.');
  MessageText := '';
  if CopyStarted then begin
    try
      RemoveNewProgram;
    except
      MessageText := GetExceptionMessage;
    end;
    try
      RestoreRegistration;
    except
      MessageText := MessageText + #13#10 + GetExceptionMessage;
    end;
    try
      RestoreSettings;
    except
      MessageText := MessageText + #13#10 + GetExceptionMessage;
    end;
  end;
  try
    if not RestoreProgram then RaiseException('Some program files could not be moved back.');
  except
    MessageText := MessageText + #13#10 + GetExceptionMessage;
  end;
  RestoreIncomplete := MessageText <> '';
  if MessageText = '' then begin
    DiscardBackup;
    if ExistingApp then begin
      try
        RestartOldApp;
      except
        MessageText := GetExceptionMessage;
      end;
    end;
  end;
  if MessageText <> '' then begin
    Log('Restore: ' + MessageText + ' (backup: "' + Backup + '").');
    SuppressibleMsgBox(MessageText + #13#10 + 'Backup: "' + Backup + '".', mbError, MB_OK, IDOK);
  end;
end;

function ScheduleRemoval(Path, ValueName, Condition: string): Boolean;
var
  Command: string;
begin
  { Delayed expansion and AutoRun are off. Percent signs still expand inside cmd quotes. }
  Command := '"' + ExpandConstant('{sys}\cmd.exe') + '" /d /v:off /c ' + Condition + 'rd /s /q "' + Path + '"';
  Result := (Pos('%', Condition + Path) = 0) and (Length(Command) <= 260) and
    RegWriteStringValue(HKCU64, RunOnceKey, ValueName, Command);
  if Result then Log('Queued removal at next sign-in: "' + Path + '".')
  else Log('Cannot queue removal at next sign-in: "' + Path + '".');
end;

{ Unfinished: also the backups of a setup that was cut off. Only when nobody needs them any more. }
function CleanOldFolders(AtSignIn, Unfinished: Boolean): Boolean;
var
  Path: string;
  Entry: TFindRec;
begin
  Result := True;
  if not FindFirst(InstallDir + '.old-*', Entry) then Exit;
  try
    repeat
      if IsBackup(Entry) then begin
        Path := ExtractFileDir(InstallDir) + '\' + Entry.Name;
        if FileExists(Path + '\restore.pending') then begin
          if not Unfinished then Continue;
          DeleteFile(Path + '\restore.pending');
        end;
        if not RemoveBackup(Path) then begin
          Result := False;
          if AtSignIn and not ScheduleRemoval(Path, '!{#PascalText(AppSlug)}-' + Entry.Name, '') then UnqueuedFiles := True;
        end;
      end;
    until not FindNext(Entry);
  finally
    FindClose(Entry);
  end;
end;

{ Another program can hold a file open, such as a log. The rest goes now, that file at the next sign-in. }
procedure RemoveData;
var
  Unless: string;
  Removed, Queued: Boolean;
begin
  { KeepNewData takes the command back when the app is installed again. This also stops it after an older setup, which does not know it. }
  Unless := 'if not exist "' + ExePath + '" ';
  Removed := RemoveTree(DataPath);
  Queued := Removed or ScheduleRemoval(DataPath, DataLeftName, Unless);
  if (LogPath <> '') and not RemoveTree(LogPath) then begin
    Removed := False;
    if not ScheduleRemoval(LogPath, LogsLeftName, Unless) then Queued := False;
  end;
  if not Queued then
    SuppressibleMsgBox('Some of the saved data could not be removed.', mbError, MB_OK, IDOK)
  else if not Removed then
    SuppressibleMsgBox('Some of the saved data could not be removed yet. Windows tries again at the next sign-in.', mbInformation, MB_OK, IDOK);
end;

{ The app is about to be installed again: the next sign-in must not delete what it saves from now on. }
procedure KeepNewData;
begin
  RegDeleteValue(HKCU64, RunOnceKey, DataLeftName);
  RegDeleteValue(HKCU64, RunOnceKey, LogsLeftName);
  if RegValueExists(HKCU64, RunOnceKey, DataLeftName) or RegValueExists(HKCU64, RunOnceKey, LogsLeftName) then
    RaiseException('The last uninstall is not finished. Sign out of Windows, sign in again and run Setup again.');
end;

{ A setup that lost power or was ended left its backup marked. We hold the transaction, so it is not at work now. }
function WasInterrupted: Boolean;
var
  Entry: TFindRec;
begin
  Result := False;
  if not FindFirst(InstallDir + '.old-*', Entry) then Exit;
  try
    repeat
      if IsBackup(Entry) and FileExists(ExtractFileDir(InstallDir) + '\' + Entry.Name + '\restore.pending') then Result := True;
    until Result or not FindNext(Entry);
  finally
    FindClose(Entry);
  end;
end;

{ If this setup is cut off, it runs once more at the next sign-in. Otherwise the user would have no program. }
procedure RepeatAtSignIn(Wanted: Boolean);
var
  Command: string;
begin
  RegDeleteValue(HKCU64, RunOnceKey, RepeatName);
  if not Wanted then Exit;
  Command := '"' + ExpandConstant('{srcexe}') + '" /SILENT /SUPPRESSMSGBOXES /NORESTART';
  if (Length(Command) > 260) or not RegWriteStringValue(HKCU64, RunOnceKey, RepeatName, Command) then
    Log('Cannot prepare to run again at the next sign-in.');
end;

{ kit.json is left when an uninstall kept the data. The app then goes by the choice in it and would ignore a new answer. }
function FirstInstall: Boolean;
begin
  Result := (Argument('UPDATE') <> '1') and not FileExists(WizardDirValue + '\{#PascalText(AppExe)}') and
    not FileExists(ExpandConstant('{#PascalText(DataDir)}\setup.json')) and
    not FileExists(ExpandConstant('{#PascalText(DataDir)}\kit.json')) and not RegKeyExists(HKCU64, UninstallKey);
end;

{ build-setup.ps1 defines NoUsageData for a program that has no address to send to: a build from source. }
function AskUsage: Boolean;
begin
#ifdef NoUsageData
  Result := False;
#else
  Result := FirstInstall;
#endif
end;

function ClaimTransaction: Boolean;
var
  Code: Integer;
begin
  Transaction := ClaimMutex(0, False, TransactionMutex);
  Code := DLLGetLastError;
  Result := (Transaction <> 0) and (Code <> 183); { ERROR_ALREADY_EXISTS }
  if not Result then begin
    if Transaction <> 0 then CloseHandle(Transaction);
    Transaction := 0;
    Log('Another installer or uninstaller holds the setup mutex, or it is unavailable.');
    SuppressibleMsgBox('Close the other installer or uninstaller for {#PascalText(AppName)} and try again.',
      mbError, MB_OK, IDOK);
  end;
end;

function InitializeSetup: Boolean;
var
  I, Separator: Integer;
  Arg: string;
begin
  for I := 1 to ParamCount do begin
    Arg := ParamStr(I);
    Separator := Pos('=', Arg);
    if Separator > 0 then Arg := Copy(Arg, 1, Separator - 1);
    if (CompareText(Arg, '/CLOSEAPPLICATIONS') = 0) or
       (CompareText(Arg, '/FORCECLOSEAPPLICATIONS') = 0) or
       (CompareText(Arg, '/RESTARTAPPLICATIONS') = 0) then begin
      Log('Setup refuses Inno options that close or restart programs.');
      Result := False;
      Exit;
    end;
  end;
  Result := ClaimTransaction;
end;

procedure InitializeWizard;
begin
  WizardForm.TasksList.Parent := WizardForm.ReadyPage;
  WizardForm.TasksList.Height := ScaleY(24);
  UsageNote := TNewStaticText.Create(WizardForm);
  UsageNote.Parent := WizardForm.ReadyPage;
  UsageNote.Caption := 'You can turn this off in Settings.';
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := PageID = wpSelectTasks;
end;

procedure CurPageChanged(PageID: Integer);
begin
  if PageID = wpReady then begin
    WizardForm.TasksList.Top := WizardForm.ReadyLabel.Top + WizardForm.ReadyLabel.Height + ScaleY(12);
    WizardForm.TasksList.Visible := AskUsage;
    UsageNote.Top := WizardForm.TasksList.Top + WizardForm.TasksList.Height + ScaleY(4);
    UsageNote.Left := WizardForm.TasksList.Left;
    UsageNote.Visible := WizardForm.TasksList.Visible;
  end;
  if (PageID = wpFinished) and (FailureText <> '') then
    WizardForm.FinishedLabel.Caption := FailureText;
end;

function PrepareToInstall(var NeedsRestart: Boolean): string;
var
  PreviousDir: string;
  Previous, Incoming: Int64;
  Pid: Integer;
begin
  Result := '';
  try
    SetPaths;
    ExistingApp := FileExists(ExePath);
    UpdateMode := Argument('UPDATE') = '1';
    Interrupted := WasInterrupted;
    if Interrupted then Log('An earlier setup was cut off. Installing over what it left.');
    if not RegQueryStringValue(HKCU64, UninstallKey, 'InstallLocation', PreviousDir) then PreviousDir := '';
    Registered := SamePath(RemoveBackslashUnlessRoot(PreviousDir), InstallDir);
    { Registered here without its program: something took the file away, such as a virus scanner. This setup repairs it. }
    if not ExistingApp and not Interrupted and not Registered and HasEntries(InstallDir) then
      RaiseException('The program folder contains files from another installation.');
    if (PreviousDir <> '') and not Registered then
      RaiseException('{#PascalText(AppName)} is already installed in another folder.');
    if UpdateMode and not ExistingApp then RaiseException('There is no installed version to update.');
    WriteUsage := AskUsage;
    OldVersion := 'none';
    if ExistingApp then begin
      OldVersion := InstalledVersion;
      StrToVersion('{#FixedVersion}', Incoming);
      { A version that was cut off never got installed, so it does not count as newer. }
      if not Interrupted and StrToVersion(OldVersion, Previous) and (ComparePackedVersion(Previous, Incoming) > 0) and (Argument('ALLOWOLDER') <> '1') then
        RaiseException('A newer version of {#PascalText(AppName)} is already installed.');
    end;
    Pid := StrToIntDef(Argument('WAITPID'), 0);
    if (Argument('WAITPID') <> '') and (Pid <= 0) then RaiseException('Invalid /WAITPID.');
    if ExistingApp then CheckOtherSessions;
    { The app ends only now that nothing stands in the way of the update. }
    if UpdateMode and not SaveStringToFile(ExpandConstant('{srcexe}') + '.ready', '', False) then
      RaiseException('Cannot tell {#PascalText(AppName)} that the setup is ready.');
    AppRan := not UpdateMode and ExistingApp and AppIsRunning;
    if not WaitForApp(not UpdateMode and ExistingApp, Pid, Seconds('WAITSECONDS', 600)) then begin
      FailureCode := TimeoutExit;
      RaiseException('{#PascalText(AppName)} is still open. Close it and run Setup again.');
    end;
    AppEnded := True;
    KeepNewData;
    CleanOldFolders(False, False);
    MakeBackup(OldVersion);
    SaveState;
    { PrepareToInstall runs before PerformInstall calls GenerateUninstallInfoFilename.
      No uninstall log is open yet, so unins000.* can move with the rest. }
    if ExistingApp or Interrupted or Registered then RepeatAtSignIn(True);
    if DirExists(InstallDir) then MoveProgram;
  except
    Result := GetExceptionMessage;
    Log(Result);
    if Backup <> '' then RollBack
    else if AppEnded and ExistingApp then RestartOldApp;
    Backup := '';
  end;
end;

procedure CheckCopiedFile;
var
  Path: string;
begin
  Path := ExpandConstant(CurrentFilename);
  if not FileExists(Path) then CopyError := 'Cannot install "' + Path + '".';
end;

#ifdef PadinaTestLateCopy
procedure BlockLastCopy;
begin
  if Argument('CUTOFF') = '1' then ExitProcess(9); { As if the power went. }
  { Inno's last file cannot replace an existing directory. Silent Inno aborts on the copy error. }
  if CreateDir(InstallDir + '\late-copy.test') then Log('Test: blocked the last file copy.')
  else CopyError := 'Cannot create the late-copy test fixture.';
end;
#endif

procedure CurStepChanged(Step: TSetupStep);
var
  Params, Choice, Version: string;
#ifdef OldUninstallKey
  OldKey: string;
#endif
begin
  if Step = ssInstall then CopyStarted := True;
  if Step <> ssPostInstall then Exit;
  try
    if CopyError <> '' then RaiseException(CopyError);
    if not RegQueryStringValue(HKCU64, UninstallKey, 'DisplayVersion', Version) or
       (Version <> '{#AppVersion}') then RaiseException('Cannot register {#PascalText(AppName)} in Installed apps.');
    InstallShortcut;
    if UpdateMode or AppRan then begin
      { Also by hand: an app that sees these words ends when it cannot start, instead of waiting behind a message. }
      Params := '--updated-from ' + OldVersion;
      if AppRan or (Argument('BACKGROUND') = '1') then Params := Params + ' --background';
      WizardForm.StatusLabel.Caption := 'Checking that {#PascalText(AppName)} starts' + #8230;
      WizardForm.Update;
      NewVersionRan := True;
#ifdef PadinaTestOpened
      StartApp(''); { As if the user opened it at this moment. }
      Sleep(4000);
#endif
      if not RunAndWatch(Params, Seconds('WATCHSECONDS', 30), False) then
        RaiseException('{#PascalText(AppName)} did not start after the installation.');
    end else if WriteUsage and not FileExists(DataPath + '\setup.json') then begin
      CheckPath(DataPath + '\setup.json');
      RequireDirectory(DataPath);
      Choice := 'false';
      if WizardIsTaskSelected('usage') then Choice := 'true';
      UsageTouched := True;
      if not SaveStringToFile(DataPath + '\setup.json', '{"usageData":' + Choice + '}', False) then
        RaiseException('Cannot save the usage data choice.');
    end;
    if (Interrupted or not ExistingApp) and not UpdateMode and not AppRan and WizardSilent then StartApp('');
    Committed := True;
  except
    FailureCode := InstallFailedExit;
    FailureText := GetExceptionMessage;
    Log(FailureText);
    RollBack;
    if (UpdateMode or AppRan) and not RestoreIncomplete then
      FailureText := FailureText + #13#10 + 'The previous version was restored.';
    Backup := '';
  end;
  if Committed then begin
    DiscardBackup;
    if Interrupted then CleanOldFolders(False, True);
#ifdef OldUninstallKey
    OldKey := UninstallRoot + '{#PascalText(OldUninstallKey)}';
    if ('{#PascalText(OldUninstallKey)}' <> '') and not SamePath(OldKey, UninstallKey) and
       RegKeyExists(HKCU64, OldKey) then begin
      if RegDeleteKeyIncludingSubkeys(HKCU64, OldKey) then
        Log('Removed the previous Installed apps entry.')
      else
        SuppressibleMsgBox('Could not remove the previous Installed apps entry.', mbError, MB_OK, IDOK);
    end;
#endif
  end;
end;

function OfferOpen: Boolean;
begin
  Result := Committed and not UpdateMode;
end;

function GetCustomSetupExitCode: Integer;
begin
  Result := FailureCode;
end;

procedure DeinitializeSetup;
begin
  if not Committed and (Backup <> '') then RollBack;
  if Transaction <> 0 then RepeatAtSignIn(False);
  if (RegistryCopy <> '') and not RestoreIncomplete then RegDeleteKeyIncludingSubkeys(HKCU64, RegistryCopy);
  if Moved <> nil then Moved.Free;
  { Inno only calls GetCustomSetupExitCode on success. The wait timeout is a
    PrepareToInstall failure, before touching the program or app registration. }
  if FailureCode = TimeoutExit then begin
    { The setup loader removes its own temporary executable after this process exits. }
    try
      RemoveTree(ExpandConstant('{tmp}'));
    except
      Log(GetExceptionMessage);
    end;
    ExitProcess(TimeoutExit);
  end;
  if Transaction <> 0 then CloseHandle(Transaction);
end;

function InitializeUninstall: Boolean;
begin
  Result := ClaimTransaction;
  if not Result or UninstallSilent then Exit;
  SetPaths;
  if not FileExists(ExePath) then
    Result := MsgBox('The program file of {#PascalText(AppName)} is missing. Perhaps a virus scanner removed it.' + #13#10#13#10 +
      'Without it, what {#PascalText(AppName)} set up outside its own folder stays on this PC. To remove that too, install {#PascalText(AppName)} again first, then uninstall it.' + #13#10#13#10 +
      'Uninstall anyway?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
end;

{ What the app wrote about its failed clean-up, for the user. }
function CleanupProblem: string;
var
  Lines: TArrayOfString;
  Line: string;
  I: Integer;
begin
  Result := '';
  if LoadStringsFromFile(DataPath + '\uninstall-problem.txt', Lines) then
    for I := 0 to GetArrayLength(Lines) - 1 do begin
      { One step at a time: Inno loses letters such as Hebrew ones when Copy or Trim stands inside another expression. }
      Line := Trim(Lines[I]);
      Line := Copy(Line, 1, 300);
      if (I < 10) and (Line <> '') then Result := Result + #13#10 + Line;
    end;
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  UninstallError: string;
begin
  if Step = usUninstall then begin
    try
      SetPaths;
      ExistingApp := FileExists(ExePath);
      if ExistingApp then CheckOtherSessions;
      if not WaitForApp(True, 0, 60) then
        RaiseException('{#PascalText(AppName)} is still open. Close it and try uninstalling again.');
      DeleteData := Argument('DELETEDATA') = '1';
      if not DeleteData and not UninstallSilent then
        DeleteData := MsgBox('Also delete everything {#PascalText(AppName)} has saved on this PC?' + #13#10#13#10 +
          'This includes settings, history, logs, and any saved accounts, sign-ins and keys. It cannot be undone.', mbConfirmation,
          MB_YESNO or MB_DEFBUTTON2) = IDYES;
      if ExistingApp then begin
        MakeBackup(InstalledVersion);
        { Prove that every file can go before the app undoes what it set up. It has to run from its own folder for that. }
        MoveProgram;
        if not RestoreProgram then RaiseException('Some program files could not be moved back.');
        Moved.Clear;
        DeleteFile(DataPath + '\uninstall-problem.txt');
        if not RunAndWatch('--cleanup', Seconds('CLEANUPSECONDS', 60), True) then begin
          if AppIsRunning then begin
            ExistingApp := False; { Do not start the app beside a clean-up that is still removing things. }
            RaiseException('{#PascalText(AppName)} is still cleaning up. Wait a minute and try uninstalling again.');
          end;
          RaiseException('{#PascalText(AppName)} could not finish cleaning up. Try uninstalling again.' + CleanupProblem);
        end;
      end else begin
        Log('The program itself is missing. Removing the rest.');
        MakeBackup('none');
      end;
      { Inno holds its .dat open without sharing. Its own uninstall code removes
        the .dat, .msg and original .exe after it has used the log. }
      MoveProgram;
      UninstallMoved := True;
    except
      UninstallError := GetExceptionMessage;
      Log(UninstallError);
      if Backup <> '' then RollBack;
      RaiseException(UninstallError);
    end;
  end else if (Step = usPostUninstall) and UninstallMoved then begin
    DeleteFile(Backup + '\restore.pending');
    RepeatAtSignIn(False); { A setup that was cut off would bring the program back. }
    if not CleanOldFolders(True, True) then begin
      if UnqueuedFiles then
        SuppressibleMsgBox('Some program files could not be scheduled for removal.', mbInformation, MB_OK, IDOK)
      else
        SuppressibleMsgBox('Some program files are still in use and will be cleared at the next sign-in.',
          mbInformation, MB_OK, IDOK);
    end;
    if not RemoveTree(InstallDir) then
      SuppressibleMsgBox('The program folder is still in use.', mbInformation, MB_OK, IDOK);
    if DeleteData then
      RemoveData
    else
      RemoveTree(DataPath + '\Updates'); { Downloaded setups. The app clears them at its next start, and there is none. }
    Log('Padina uninstall finished.');
  end;
end;

procedure DeinitializeUninstall;
begin
  if Moved <> nil then Moved.Free;
  if Transaction <> 0 then CloseHandle(Transaction);
end;
