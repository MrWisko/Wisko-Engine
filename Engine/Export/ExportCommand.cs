using Wisko.Engine.Projects;

namespace Wisko.Engine.Export;

/// <summary>
/// Exporting without the editor's window: <c>Wisko.exe --export "&lt;project folder&gt;"</c>, for build
/// scripts and tests. Uses the project's ExportSettings.json (the defaults when it has none; the file is never changed
/// unless --save-settings is given). Options:
/// <list type="bullet">
/// <item>--output &lt;folder&gt;: export there this time;</item>
/// <item>--replace: an earlier export with the same names may be replaced;</item>
/// <item>--zip / --no-zip, --installer / --no-installer, --development / --release: override the settings this time;</item>
/// <item>--validate-only: run the checks and stop;</item>
/// <item>--save-settings: save the settings used (with new identifiers) to the project's ExportSettings.json.</item>
/// </list>
/// Exit codes: 0 done, 1 the export failed, 2 the checks found errors or the arguments are wrong, 3 cancelled (Ctrl+C).
/// </summary>
public static class ExportCommand
{
    public const string Flag = "--export";

    public static bool IsRequested(string[] args) => args.Any(a => a.Equals(Flag, StringComparison.OrdinalIgnoreCase));

    public static int Run(string[] args, ExportEnvironment? environment = null)
    {
        string? project = null, output = null;
        bool replace = false, validateOnly = false, saveSettings = false;
        bool? zip = null, installer = null, development = null;
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg.ToLowerInvariant())
            {
                case Flag:
                    if (i + 1 >= args.Length)
                    {
                        return Usage("--export needs the project folder");
                    }

                    project = args[++i];
                    break;
                case "--output":
                    if (i + 1 >= args.Length)
                    {
                        return Usage("--output needs a folder");
                    }

                    output = args[++i];
                    break;
                case "--replace": replace = true; break;
                case "--zip": zip = true; break;
                case "--no-zip": zip = false; break;
                case "--installer": installer = true; break;
                case "--no-installer": installer = false; break;
                case "--development": development = true; break;
                case "--release": development = false; break;
                case "--validate-only": validateOnly = true; break;
                case "--save-settings": saveSettings = true; break;
                default:
                    if (arg.StartsWith("--", StringComparison.Ordinal))
                    {
                        return Usage($"unknown option {arg}");
                    }

                    break;
            }
        }

        if (project is null || !Directory.Exists(project))
        {
            return Usage("the project folder does not exist");
        }

        project = Path.GetFullPath(project);
        var info = ProjectStore.ReadProject(project);
        if (info is null)
        {
            Console.Error.WriteLine($"[Export] {project} is not a Wisko project this version can open.");
            return 2;
        }

        // The default export folder: the workspace's Exports, also for a project registered from elsewhere.
        var workspaceExports = ExportSettings.WorkspaceExportsOf(project) ?? Workspaces.WorkspaceFolder.ExportsForRegistered(project, info.Id);
        var settings = ExportSettings.Load(project, info.Name, info.Id, out var exists, out var problem, workspaceExports);
        if (settings is null)
        {
            Console.Error.WriteLine($"[Export] ExportSettings.json cannot be used: {problem}");
            return 2;
        }

        Console.WriteLine($"[Export] Project: {info.Name} ({(exists ? "ExportSettings.json" : "default export settings")})");
        var stored = settings;
        if (output is not null)
        {
            settings = settings with { OutputDirectory = Path.GetFullPath(output) };
        }

        settings = settings with
        {
            MakeZip = zip ?? settings.MakeZip,
            MakeInstaller = installer ?? settings.MakeInstaller,
            Configuration = development is null ? settings.Configuration : development.Value ? Runtime.GameBuildConfiguration.Development : Runtime.GameBuildConfiguration.Release
        };

        // --save-settings saves the settings used. Without it, the first export still saves the project's settings (the
        // options given for this run left out): the game id and the installer identity must stay the same from export to
        // export, or a new installer would install a second copy instead of updating the game.
        var toSave = saveSettings ? settings : !exists && !validateOnly ? stored : null;
        if (toSave is not null)
        {
            if (!toSave.TrySave(project, out var saveError, workspaceExports))
            {
                Console.Error.WriteLine($"[Export] ExportSettings.json could not be saved: {saveError}");
                return 1;
            }

            Console.WriteLine("[Export] Saved the export settings to the project's ExportSettings.json.");
        }

        environment ??= ExportEnvironment.Current();
        if (validateOnly)
        {
            var validation = ExportValidator.Validate(project, settings, environment, replace);
            Print(validation.Issues);
            Console.WriteLine($"[Export] Estimated size: game folder {ExportValidator.Megabytes(validation.EstimatedFolderBytes)} MB, ZIP {ExportValidator.Megabytes(validation.EstimatedZipBytes)} MB");
            Console.WriteLine(validation.HasErrors ? "[Export] The checks found errors." : "[Export] The checks passed.");
            return validation.HasErrors ? 2 : 0;
        }

        using var cancel = new CancellationTokenSource();
        ConsoleCancelEventHandler onCancel = (_, e) =>
        {
            e.Cancel = true;
            cancel.Cancel();
        };
        Console.CancelKeyPress += onCancel;
        try
        {
            var exporter = new GameExporter(environment);
            var result = exporter.Export(new ExportRequest(project, settings, replace), cancel.Token);
            Print(result.Issues);
            if (result.Succeeded)
            {
                Console.WriteLine($"[Export] Game folder: {result.GameFolder} ({result.FolderFiles} files, {ExportValidator.Megabytes(result.FolderBytes)} MB)");
                if (result.ZipPath is not null)
                {
                    Console.WriteLine($"[Export] ZIP: {result.ZipPath} ({ExportValidator.Megabytes(result.ZipBytes ?? 0)} MB)");
                }

                if (result.InstallerPath is not null)
                {
                    Console.WriteLine($"[Export] Installer: {result.InstallerPath} ({ExportValidator.Megabytes(result.InstallerBytes ?? 0)} MB)");
                }
            }

            if (result.ReportPath is not null)
            {
                Console.WriteLine($"[Export] Report: {result.ReportPath}");
            }

            return result.Succeeded ? 0 : result.Cancelled ? 3 : result.Validation is { HasErrors: true } ? 2 : 1;
        }
        finally
        {
            Console.CancelKeyPress -= onCancel;
        }
    }

    private static void Print(IEnumerable<ExportIssue> issues)
    {
        foreach (var issue in issues.OrderBy(i => i.Severity))
        {
            Console.WriteLine($"[Export] {issue}");
        }
    }

    private static int Usage(string problem)
    {
        Console.Error.WriteLine($"[Export] {problem}. Usage: --export \"<project folder>\" [--output <folder>] [--replace] [--zip|--no-zip] [--installer|--no-installer] [--release|--development] [--validate-only] [--save-settings]");
        return 2;
    }
}
