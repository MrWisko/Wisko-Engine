using System.Diagnostics;
using System.Text;
using Wisko.Engine.Runtime;

namespace Wisko.Engine.Export;

/// <summary>
/// The game's Windows installer, made with Inno Setup 6, the tool Wisko's own installer uses. The
/// installer installs only the game (no editor, no Wisko), for the current user (no administrator rights:
/// %LOCALAPPDATA%\Programs\&lt;Game&gt;), with a Start menu shortcut, an optional desktop shortcut, an uninstaller and the
/// game's version in Windows' Apps list. Players' saves and settings live in %LOCALAPPDATA%\Wisko Games\&lt;game id&gt;,
/// outside the install folder: updating or uninstalling keeps them. An update replaces the game's own folders (Runtime,
/// Content, Licenses), only when the chosen folder held the game before.
/// </summary>
public static class InstallerBuilder
{
    public const string CompilerEnvironmentVariable = "WISKO_INNO_SETUP";

    /// <summary>ISCC.exe of Inno Setup 6 (the environment variable, then its usual per-user and per-computer folders); null when not installed.</summary>
    public static string? FindCompiler()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var candidates = new List<string>();
        if (Environment.GetEnvironmentVariable(CompilerEnvironmentVariable) is { Length: > 0 } configured)
        {
            candidates.Add(configured);
        }

        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Inno Setup 6", "ISCC.exe"));
        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Inno Setup 6", "ISCC.exe"));
        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Inno Setup 6", "ISCC.exe"));
        return candidates.FirstOrDefault(File.Exists);
    }

    /// <summary>Text inside an Inno Setup value or quoted parameter: braces doubled (they start constants), quotes doubled.</summary>
    public static string Escape(string text) => text.Replace("{", "{{", StringComparison.Ordinal).Replace("\"", "\"\"", StringComparison.Ordinal);

    /// <summary>The setup script for <paramref name="gameFolder"/> (a finished game folder); the installer is written to <paramref name="outputFolder"/>.</summary>
    public static string Script(ExportSettings settings, string gameFolder, string outputFolder, string outputBaseName, string? iconFile)
    {
        ExportSettings.TryParseVersion(settings.Version, out var n, out _);
        var name = Escape(settings.Name);
        var exe = Escape(settings.ExecutableName) + ".exe";
        var publisher = Escape(settings.Publisher.Length > 0 ? settings.Publisher : settings.Name);
        var builder = new StringBuilder();
        builder.AppendLine("; Made by Wisko Engine's Export Game (Game Export V1). Build with Inno Setup 6: ISCC.exe <this file>.");
        builder.AppendLine("[Setup]");
        builder.AppendLine($"AppId={{{{{settings.InstallerId.ToUpperInvariant()}}}");
        builder.AppendLine($"AppName={name}");
        builder.AppendLine($"AppVersion={Escape(settings.Version)}");
        builder.AppendLine($"AppVerName={name} {Escape(settings.Version)}");
        builder.AppendLine($"AppPublisher={publisher}");
        if (settings.Copyright.Length > 0)
        {
            builder.AppendLine($"AppCopyright={Escape(settings.Copyright)}");
            builder.AppendLine($"VersionInfoCopyright={Escape(settings.Copyright)}");
        }

        builder.AppendLine($"VersionInfoVersion={n[0]}.{n[1]}.{n[2]}.{n[3]}");
        builder.AppendLine($"VersionInfoProductName={name}");
        builder.AppendLine($"VersionInfoProductVersion={Escape(settings.Version)}");
        builder.AppendLine($"VersionInfoDescription={name} setup");
        builder.AppendLine($"VersionInfoCompany={publisher}");
        builder.AppendLine($"DefaultDirName={{autopf}}\\{name}");
        builder.AppendLine($"DefaultGroupName={name}");
        builder.AppendLine("DisableProgramGroupPage=yes");
        builder.AppendLine("UsePreviousAppDir=yes");
        builder.AppendLine("UsePreviousTasks=yes");
        // Per user: no administrator rights, nothing outside the person's own folders.
        builder.AppendLine("PrivilegesRequired=lowest");
        builder.AppendLine("ArchitecturesAllowed=x64compatible");
        builder.AppendLine("ArchitecturesInstallIn64BitMode=x64compatible");
        builder.AppendLine("MinVersion=10.0.17763");
        builder.AppendLine($"OutputDir={Escape(outputFolder)}");
        builder.AppendLine($"OutputBaseFilename={Escape(outputBaseName)}");
        if (iconFile is not null)
        {
            builder.AppendLine($"SetupIconFile={Escape(iconFile)}");
        }

        builder.AppendLine($"UninstallDisplayIcon={{app}}\\{exe}");
        builder.AppendLine($"UninstallDisplayName={name}");
        builder.AppendLine("Compression=lzma2/max");
        builder.AppendLine("SolidCompression=yes");
        // The running game holds this mutex: Setup and Uninstall wait until it is closed.
        builder.AppendLine($"AppMutex={GameManifest.RunningMutexName(settings.GameId)}");
        builder.AppendLine("CloseApplications=yes");
        builder.AppendLine("RestartApplications=no");
        builder.AppendLine("ShowLanguageDialog=no");
        builder.AppendLine("WizardStyle=modern");
        builder.AppendLine();
        builder.AppendLine("[Languages]");
        builder.AppendLine("Name: \"english\"; MessagesFile: \"compiler:Default.isl\"");
        builder.AppendLine();
        builder.AppendLine("[Tasks]");
        builder.AppendLine("Name: \"desktopicon\"; Description: \"{cm:CreateDesktopIcon}\"; GroupDescription: \"{cm:AdditionalIcons}\""
                           + (settings.InstallerDesktopShortcut ? string.Empty : "; Flags: unchecked"));
        builder.AppendLine();
        // An update removes the previous version's files first (a file the new version no longer has must not stay
        // behind), only in a folder that held this game: never in a folder the person chose that holds something else.
        builder.AppendLine("[InstallDelete]");
        foreach (var folder in new[] { "Runtime", "Content", "Licenses" })
        {
            builder.AppendLine($"Type: filesandordirs; Name: \"{{app}}\\{folder}\"; Check: WasGameFolder");
        }

        builder.AppendLine($"Type: files; Name: \"{{app}}\\{exe}\"; Check: WasGameFolder");
        builder.AppendLine();
        builder.AppendLine("[Files]");
        builder.AppendLine($"Source: \"{Escape(gameFolder)}\\*\"; DestDir: \"{{app}}\"; Flags: ignoreversion recursesubdirs createallsubdirs");
        builder.AppendLine();
        builder.AppendLine("[Icons]");
        builder.AppendLine($"Name: \"{{autoprograms}}\\{name}\"; Filename: \"{{app}}\\{exe}\"; WorkingDir: \"{{app}}\"");
        builder.AppendLine($"Name: \"{{autodesktop}}\\{name}\"; Filename: \"{{app}}\\{exe}\"; WorkingDir: \"{{app}}\"; Tasks: desktopicon");
        builder.AppendLine();
        builder.AppendLine("[Run]");
        builder.AppendLine($"Filename: \"{{app}}\\{exe}\"; Description: \"Start {name}\"; Flags: nowait postinstall skipifsilent");
        builder.AppendLine();
        builder.AppendLine("[Code]");
        builder.AppendLine("var");
        builder.AppendLine("  GameFolderBeforeInstall: Boolean;");
        builder.AppendLine();
        builder.AppendLine("function WasGameFolder(): Boolean;");
        builder.AppendLine("begin");
        builder.AppendLine("  Result := GameFolderBeforeInstall;");
        builder.AppendLine("end;");
        builder.AppendLine();
        builder.AppendLine("function PrepareToInstall(var NeedsRestart: Boolean): String;");
        builder.AppendLine("begin");
        builder.AppendLine($"  GameFolderBeforeInstall := FileExists(ExpandConstant('{{app}}\\{exe.Replace("'", "''", StringComparison.Ordinal)}'))");
        builder.AppendLine("    and FileExists(ExpandConstant('{app}\\Content\\wisko-game.json'));");
        builder.AppendLine("  Result := '';");
        builder.AppendLine("end;");
        return builder.ToString();
    }

    /// <summary>
    /// Builds the installer: writes the script next to <paramref name="outputFolder"/>'s file and runs ISCC. Returns the
    /// installer's path; throws with ISCC's output when it fails. Cancelling stops ISCC.
    /// </summary>
    public static string Build(string compiler, ExportSettings settings, string gameFolder, string outputFolder, string outputBaseName, string? iconFile,
        string workFolder, CancellationToken cancel)
    {
        var script = Path.Combine(workFolder, "installer.iss");
        File.WriteAllText(script, Script(settings, gameFolder, outputFolder, outputBaseName, iconFile), new UTF8Encoding(true));
        var start = new ProcessStartInfo(compiler)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = workFolder
        };
        start.ArgumentList.Add("/Q");
        start.ArgumentList.Add(script);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Inno Setup could not be started");
        var output = new StringBuilder();
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (output) output.AppendLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (output) output.AppendLine(e.Data); };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        while (!process.WaitForExit(200))
        {
            if (cancel.IsCancellationRequested)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                }

                process.WaitForExit();
                cancel.ThrowIfCancellationRequested();
            }
        }

        process.WaitForExit();
        var installer = Path.Combine(outputFolder, outputBaseName + ".exe");
        if (process.ExitCode != 0 || !File.Exists(installer))
        {
            string text;
            lock (output)
            {
                text = output.ToString().Trim();
            }

            throw new InvalidOperationException($"Inno Setup could not build the installer (exit code {process.ExitCode}): {Tail(text, 1200)}");
        }

        return installer;
    }

    private static string Tail(string text, int length) => text.Length <= length ? text : "…" + text[^length..];
}
