; Wisko for Windows: the Inno Setup 6 script for the installer (Wisko-<version>-win-x64-setup.exe).
;
; Built by scripts\build-windows-app.ps1 -Package, which publishes the app (dist\Wisko, with its built-in project
; templates in Templates\) and passes its folder here:
;   ISCC.exe /DAppVersion=0.1.0 /DSourceDir=<dist\Wisko> /DOutputDir=<dist>
;            /DIconFile=<branding\AppIcon\Wisko-AppIcon.ico> /DWizardImages=<branding\Installer\Wisko-WizardImage-*.png>
;            /DWizardSmallImages=<branding\Installer\Wisko-WizardSmallImage-*.png> packaging\windows\Wisko.iss
;
; What it does (see packaging\windows\README.md for the reasons and the test procedure):
; - installs for the current user by default (%LOCALAPPDATA%\Programs\Wisko, no administrator rights); "Install for all
;   users" (Program Files) is offered on the first page;
; - Start menu entry; desktop shortcut only when chosen. The example projects ship as built-in templates inside the
;   program folder ({app}\Templates; the Hub's New World > More Templates makes projects from them). Setup never writes
;   into Documents or a workspace: Wisko asks where the workspace goes when it first starts (Workspace V1);
; - an upgrade (same AppId) installs over the previous version in the same folder, removing the previous version's
;   program files first; projects, History, preferences and logs are never touched;
; - uninstalling removes the program folder only. Workspaces and everything in them (projects, reusable assets, exports,
;   backups, templates), History and %LOCALAPPDATA%\Wisko (preferences, the workspace choice, logs) stay, and so do
;   example projects an earlier setup copied into Documents\Wisko\Projects;
; - while Wisko.exe in the folder runs, setup and the uninstaller refuse before changing anything;
; - a development version (a pre-release label, such as 1.0.0-dev) gets Windows' numeric file version without the label,
;   and never replaces an installed release of Wisko: it refuses before changing anything (scripts\build-windows-app.ps1
;   -Install refuses the same). It installs on a computer without a release, or over another development version.
;
; Branding: the setup icon is /DIconFile and the uninstall icon is Wisko.exe's own (Game\Wisko.Editor.csproj
; ApplicationIcon); the wizard images are /DWizardImages (the Finished page) and /DWizardSmallImages (the other pages),
; one file per display scaling, from which Setup picks the exact fit. All follow the files in branding\ (see BRANDING.md).

#ifndef AppVersion
  #error Define AppVersion (build with scripts\build-windows-app.ps1 -Package)
#endif
; Windows' file and product versions (VersionInfoVersion, VersionInfoProductVersion) take numbers only: a development
; version's are its version without the pre-release label (1.0.0-dev -> 1.0.0.0), and the product version as text keeps
; it, as everything people see does (the Apps list, the setup's pages and file name). A release is unchanged.
#if Pos("-", AppVersion) > 0
  #define NumericVersion Copy(AppVersion, 1, Pos("-", AppVersion) - 1)
  #define PreRelease
#else
  #define NumericVersion AppVersion
#endif
#ifndef SourceDir
  #error Define SourceDir: the published app folder (dist\Wisko)
#endif
#ifndef OutputDir
  #define OutputDir "."
#endif
#ifndef IconFile
  #error Define IconFile: the setup icon (branding\AppIcon\Wisko-AppIcon.ico)
#endif
#ifndef WizardImages
  #error Define WizardImages: the large wizard images (branding\Installer\Wisko-WizardImage-*.png)
#endif
#ifndef WizardSmallImages
  #error Define WizardSmallImages: the small wizard images (branding\Installer\Wisko-WizardSmallImage-*.png)
#endif

; /DInstallerTest makes an isolated test build (packaging\windows\README.md, "Testing the installer"): another AppId
; and name, so a test install never meets a real Wisko installation, its shortcuts or its Apps entry. Release builds
; never define it.
; /DInstallerTestNoVcRuntime (test builds only) makes setup act as if the Visual C++ runtime were missing.
#ifdef InstallerTestNoVcRuntime
  #ifndef InstallerTest
    #error InstallerTestNoVcRuntime is for installer test builds only
  #endif
#endif
#ifdef InstallerTest
  #define AppGuid "6E0B4F51-9C2A-4B7E-8D35-0F6A1C9E2B74"
  #define AppDisplayName "Wisko Installer Test"
#else
  #define AppGuid "1F1F2E25-3D43-4D51-A531-87DB5CD0F33A"
  #define AppDisplayName "Wisko"
#endif
#define AppIdValue "{{" + AppGuid + "}"

[Setup]
; Never change the release AppId: it is how an upgrade finds the installed Wisko.
AppId={#AppIdValue}
AppName={#AppDisplayName}
AppVersion={#AppVersion}
AppVerName={#AppDisplayName} {#AppVersion}
AppPublisher=Wisko Industry Development
AppCopyright=Copyright 2026 Wisko Industry Development
VersionInfoVersion={#NumericVersion}.0
VersionInfoProductName=Wisko Engine
VersionInfoProductVersion={#NumericVersion}
#ifdef PreRelease
; The product version as text, with the label (Windows shows it in the setup file's properties).
VersionInfoProductTextVersion={#AppVersion}
#endif
VersionInfoDescription=Wisko Engine {#AppVersion} setup
VersionInfoCopyright=Copyright 2026 Wisko Industry Development
DefaultDirName={autopf}\{#AppDisplayName}
DefaultGroupName={#AppDisplayName}
DisableProgramGroupPage=yes
UsePreviousAppDir=yes
UsePreviousTasks=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 11 is the supported, tested target of 0.1.0. Windows 10 1809 (within the .NET 10 runtime's range) is accepted
; so it is not blocked, but it is not verified and not advertised as supported (packaging\windows\README.md).
MinVersion=10.0.17763
OutputDir={#OutputDir}
#ifdef InstallerTest
OutputBaseFilename=Wisko-{#AppVersion}-win-x64-setup-INSTALLER-TEST
#else
OutputBaseFilename=Wisko-{#AppVersion}-win-x64-setup
#endif
SetupIconFile={#IconFile}
WizardImageFile={#WizardImages}
WizardSmallImageFile={#WizardSmallImages}
UninstallDisplayIcon={app}\Wisko.exe
UninstallDisplayName={#AppDisplayName} {#AppVersion}
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
; A running Wisko is never closed by setup (it could hold unsaved work): setup and the uninstaller refuse while Wisko.exe
; in the chosen folder runs, before changing anything ([Code] below).
CloseApplications=no
RestartApplications=no
SetupLogging=yes
ShowLanguageDialog=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; An upgrade first removes the previous version's program files (only file types Wisko itself installs here, so a
; library a newer version no longer uses does not linger). User data never lives in the program folder. Only in a
; folder that already holds Wisko.exe: a folder chosen by hand that holds something else loses nothing.
Type: files; Name: "{app}\*.dll"; Check: WasWiskoFolder
; Wisko's own executables only (never setup's uninstaller, unins000.exe).
Type: files; Name: "{app}\Wisko.exe"; Check: WasWiskoFolder
Type: files; Name: "{app}\createdump.exe"; Check: WasWiskoFolder
Type: files; Name: "{app}\*.json"; Check: WasWiskoFolder
Type: files; Name: "{app}\*.pdb"; Check: WasWiskoFolder
Type: files; Name: "{app}\*.txt"; Check: WasWiskoFolder
Type: files; Name: "{app}\*.md"; Check: WasWiskoFolder
Type: filesandordirs; Name: "{app}\runtimes"; Check: WasWiskoFolder
Type: filesandordirs; Name: "{app}\licenses"; Check: WasWiskoFolder
; Earlier versions' example projects in the program folder (now the built-in templates), and the templates, which every
; update replaces whole (a developer's own templates live in their workspace, never here).
Type: filesandordirs; Name: "{app}\Examples"; Check: WasWiskoFolder
Type: filesandordirs; Name: "{app}\Templates"; Check: WasWiskoFolder
; Game Export V1: the player runtime Export Game copies into exported games (replaced whole by every update).
Type: filesandordirs; Name: "{app}\PlayerRuntime"; Check: WasWiskoFolder

[Files]
; The app with its built-in project templates ({#SourceDir}\Templates -> {app}\Templates).
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
#ifdef VcRuntimeDir
; Microsoft's Visual C++ runtime DLLs (from Visual Studio's redistributable files, Microsoft.VC14x.CRT), next to
; Wisko.exe, only on a computer whose Windows lacks runtime 14.44 or later: Wisko then needs no separate download and
; no administrator rights. A computer that has the runtime keeps using Windows' own. An upgrade removes them first
; ([InstallDelete] {app}\*.dll), so a later check decides again.
Source: "{#VcRuntimeDir}\msvcp140.dll"; DestDir: "{app}"; Flags: ignoreversion; Check: InstallBundledVisualCpp
Source: "{#VcRuntimeDir}\vcruntime140.dll"; DestDir: "{app}"; Flags: ignoreversion; Check: InstallBundledVisualCpp
Source: "{#VcRuntimeDir}\vcruntime140_1.dll"; DestDir: "{app}"; Flags: ignoreversion; Check: InstallBundledVisualCpp
#endif

[Icons]
Name: "{autoprograms}\{#AppDisplayName}"; Filename: "{app}\Wisko.exe"; WorkingDir: "{app}"; Comment: "Wisko game engine editor"
Name: "{autodesktop}\{#AppDisplayName}"; Filename: "{app}\Wisko.exe"; WorkingDir: "{app}"; Comment: "Wisko game engine editor"; Tasks: desktopicon

[Run]
Filename: "{app}\Wisko.exe"; Description: "{cm:LaunchProgram,{#AppDisplayName}}"; Flags: nowait postinstall skipifsilent

[Code]
const
  // Microsoft's permanent link to the latest supported Visual C++ v14 Redistributable for x64.
  VisualCppDownload = 'https://aka.ms/vc14/vc_redist.x64.exe';
  // Assimp64.dll and nfd.dll are built with MSVC 14.44; Microsoft requires the runtime to be at least as new.
  VisualCppRequired = 14044;

var
  // Whether the chosen folder held Wisko.exe before this setup changed anything; [InstallDelete] uses it, because its
  // own entries delete Wisko.exe on the way.
  WiskoFolderBeforeInstall: Boolean;
  // What to tell the person about the Microsoft Visual C++ runtime ('' when it is there).
  VisualCppNotice: String;

// The Microsoft Visual C++ runtime in Windows' system folder, as major * 1000 + minor: the lowest version of the DLLs
// Wisko's libraries use, or 0 when one is missing. Wisko makes the same check when it starts (VisualCppRuntime.cs).
function VisualCppRuntimeVersion(): Integer;
var
  Files: array[0..2] of String;
  I, Version: Integer;
  VersionMS, VersionLS: Cardinal;
begin
#ifdef InstallerTestNoVcRuntime
  Result := 0;
  Exit;
#endif
  Files[0] := 'vcruntime140.dll';
  Files[1] := 'vcruntime140_1.dll';
  Files[2] := 'msvcp140.dll';
  Result := 999999;
  for I := 0 to 2 do
  begin
    if not GetVersionNumbers(ExpandConstant('{sys}\') + Files[I], VersionMS, VersionLS) then
    begin
      Result := 0;
      Exit;
    end;
    Version := (VersionMS shr 16) * 1000 + (VersionMS and $FFFF);
    if Version < Result then
      Result := Version;
  end;
end;

// Whether setup puts its bundled Visual C++ runtime DLLs next to Wisko.exe: only when Windows' own is missing or
// older than Wisko needs (and only in a build that bundles them, /DVcRuntimeDir).
function InstallBundledVisualCpp(): Boolean;
begin
#ifdef VcRuntimeDir
  Result := VisualCppRuntimeVersion() < VisualCppRequired;
#else
  Result := False;
#endif
end;

// Wisko installs and runs without the runtime; only model import and file dialogs need it. Setup never downloads or
// installs Microsoft's redistributable package: a build that bundles the runtime DLLs puts them next to Wisko.exe when
// Windows lacks them; otherwise setup says what is missing and names Microsoft's download.
procedure CheckVisualCppRuntime();
var
  Version: Integer;
begin
  if InstallBundledVisualCpp() then
  begin
    Log('Microsoft Visual C++ runtime: Windows lacks 14.44 or later; the bundled runtime DLLs were installed next to Wisko.exe');
    Exit;
  end;
  Version := VisualCppRuntimeVersion();
  if Version >= VisualCppRequired then
  begin
    Log(Format('Microsoft Visual C++ runtime %d.%d found', [Version div 1000, Version mod 1000]));
    Exit;
  end;
  if Version = 0 then
    VisualCppNotice := 'Model import and file dialogs in Wisko need the Microsoft Visual C++ Redistributable (x64), which is not installed on this computer.'
  else
    VisualCppNotice := Format('Model import in Wisko needs the Microsoft Visual C++ Redistributable (x64) 14.44 or later; this computer has %d.%d.', [Version div 1000, Version mod 1000]);
  Log(VisualCppNotice + ' Microsoft''s download: ' + VisualCppDownload);
end;

procedure CurPageChanged(CurPageID: Integer);
var
  ErrorCode: Integer;
begin
  if (CurPageID <> wpFinished) or (VisualCppNotice = '') or WizardSilent() then
    Exit;
  if MsgBox(VisualCppNotice + #13#10#13#10 + 'Everything else in Wisko works without it. Microsoft''s official installer for it is:' + #13#10
    + VisualCppDownload + #13#10#13#10 + 'Open this link in your browser now? (Setup does not download or install it.)', mbConfirmation, MB_YESNO) = IDYES then
  begin
    if not ShellExecAsOriginalUser('open', VisualCppDownload, '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode) then
      Log(Format('Could not open %s (error %d)', [VisualCppDownload, ErrorCode]));
  end;
end;

// Whether the chosen folder holds a Wisko installation now.
function IsWiskoFolder(): Boolean;
begin
  Result := FileExists(ExpandConstant('{app}\Wisko.exe'));
end;

// Whether the chosen folder held a Wisko installation when setup started installing (an upgrade): only then are old
// program files removed.
function WasWiskoFolder(): Boolean;
begin
  Result := WiskoFolderBeforeInstall;
end;

// Whether the Wisko.exe in the chosen folder is running: a running program cannot be opened for exclusive writing.
function WiskoIsRunning(): Boolean;
var
  Stream: TFileStream;
begin
  Result := False;
  if not IsWiskoFolder() then
    Exit;
  try
    Stream := TFileStream.Create(ExpandConstant('{app}\Wisko.exe'), fmOpenReadWrite or fmShareExclusive);
    Stream.Free;
  except
    Result := True;
  end;
end;

// Before anything is installed: refuse while Wisko runs from the folder (an upgrade would replace its files).
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  WiskoFolderBeforeInstall := IsWiskoFolder();
  if WiskoIsRunning() then
    Result := 'Wisko is running from ' + ExpandConstant('{app}') + '. Close it (save your work first), then run setup again. Nothing has been changed.';
end;

#ifdef PreRelease
// The version of the release of this Wisko (this AppId) installed for this user or for all users, or '' when none is
// (no installation, or a development version).
function InstalledReleaseVersion(): String;
var
  Key, Version: String;
begin
  Result := '';
  Key := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' + '{' + '{#AppGuid}' + '}_is1';
  if not RegQueryStringValue(HKCU, Key, 'DisplayVersion', Version) then
    if not RegQueryStringValue(HKLM64, Key, 'DisplayVersion', Version) then
      if not RegQueryStringValue(HKLM32, Key, 'DisplayVersion', Version) then
        Exit;
  if (Version <> '') and (Pos('-', Version) = 0) then
    Result := Version;
end;

// A development version never replaces an installed release: before any page, and before anything changes.
function InitializeSetup(): Boolean;
var
  Release: String;
begin
  Result := True;
  Release := InstalledReleaseVersion();
  if Release = '' then
    Exit;
  Log('{#AppDisplayName} ' + Release + ' (a release) is installed: this development version ({#AppVersion}) does not replace it. Nothing has been changed.');
  SuppressibleMsgBox('This is a development version of {#AppDisplayName} ({#AppVersion}). It does not replace the installed release, {#AppDisplayName} ' + Release + '.'
    + #13#10#13#10 + 'Nothing has been changed. A development version installs on a computer without a release of {#AppDisplayName}, or over another development version.',
    mbError, MB_OK, IDOK);
  Result := False;
end;
#endif

function InitializeUninstall(): Boolean;
begin
  Result := not WiskoIsRunning();
  if not Result then
    SuppressibleMsgBox('Wisko is running from ' + ExpandConstant('{app}') + '. Close it (save your work first), then uninstall again. Nothing has been changed.', mbError, MB_OK, IDOK);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    CheckVisualCppRuntime();
end;
