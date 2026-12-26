using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Wisko.Engine.Export;

/// <summary>
/// The export's report: "Export Reports" in the export folder gets one text file people read and one
/// JSON manifest tools read, for every export that got past its checks (earlier reports are kept). Neither holds paths
/// of this computer: files are named relative to the game folder or the project, and any path in a message is replaced
/// with "&lt;local path&gt;".
/// </summary>
public static class ExportReport
{
    public static (string Text, string Json) Write(string outputDirectory, ExportResult result, ExportEnvironment environment, DateTimeOffset started)
    {
        var settings = result.Validation!.Settings;
        var folder = Path.Combine(outputDirectory, GameExporter.ReportsFolder);
        Directory.CreateDirectory(folder);
        var stamp = started.ToLocalTime().ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture);
        var baseName = $"{settings.ExecutableName} {settings.Version} {stamp}";
        var text = Path.Combine(folder, baseName + ".txt");
        var json = Path.Combine(folder, baseName + ".json");
        File.WriteAllText(text, Text(result, environment, started));
        File.WriteAllText(json, Json(result, environment, started));
        return (text, json);
    }

    private static string Size(long bytes) => bytes >= 1024 * 1024
        ? (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB"
        : (bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB";

    public static string Text(ExportResult result, ExportEnvironment environment, DateTimeOffset started)
    {
        var validation = result.Validation!;
        var settings = validation.Settings;
        var b = new StringBuilder();
        b.AppendLine($"Wisko Engine game export: {settings.Name} {settings.Version}");
        b.AppendLine(new string('=', 60));
        b.AppendLine($"Result:        {(result.Succeeded ? "exported" : result.Cancelled ? "cancelled" : "FAILED")}");
        if (result.Failure is not null)
        {
            b.AppendLine($"Why:           {ExportValidator.ScrubLocalPaths(result.Failure)}");
        }

        b.AppendLine($"Started:       {started.ToLocalTime():yyyy-MM-dd HH:mm:ss}");
        b.AppendLine($"Duration:      {result.Duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s");
        b.AppendLine($"Editor:        Wisko {environment.EditorVersion}");
        b.AppendLine($"Runtime:       Wisko player {environment.Template?.EngineVersion}, .NET {environment.Template?.DotnetVersion} (included)");
        b.AppendLine($"Platform:      Windows x64");
        b.AppendLine($"Configuration: {settings.Configuration}{(settings.DiagnosticLogging ? ", diagnostic logging" : string.Empty)}");
        b.AppendLine($"Content:       {settings.Content}{(settings.IncludeSourceModels ? ", with original model files" : string.Empty)}");
        b.AppendLine($"Game id:       {settings.GameId} (players' saves: %LOCALAPPDATA%\\Wisko Games\\{settings.GameId})");
        b.AppendLine();
        b.AppendLine("Results");
        if (result.Succeeded)
        {
            b.AppendLine($"  Game folder: {settings.ExecutableName}\\ ({result.FolderFiles} files, {Size(result.FolderBytes)})");
            if (result.ZipPath is not null)
            {
                b.AppendLine($"  ZIP:         {Path.GetFileName(result.ZipPath)} ({Size(result.ZipBytes ?? 0)})");
            }

            if (result.InstallerPath is not null)
            {
                b.AppendLine($"  Installer:   {Path.GetFileName(result.InstallerPath)} ({Size(result.InstallerBytes ?? 0)})");
            }
        }
        else
        {
            b.AppendLine("  None: the export folder was not changed.");
        }

        if (result.CookedModels > 0)
        {
            b.AppendLine($"  Models:      {result.CookedModels} cooked ({Size(result.ModelSourceBytes)} of model files -> {Size(result.ModelCookedBytes)})");
        }

        b.AppendLine();
        b.AppendLine("Steps");
        foreach (var (step, time) in result.Steps)
        {
            b.AppendLine($"  {step,-28} {time.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture),8} s");
        }

        foreach (var severity in new[] { ExportIssueSeverity.Error, ExportIssueSeverity.Warning, ExportIssueSeverity.Info })
        {
            var issues = result.Issues.Where(i => i.Severity == severity).ToList();
            if (issues.Count == 0)
            {
                continue;
            }

            b.AppendLine();
            b.AppendLine($"{severity}s ({issues.Count})");
            foreach (var issue in issues)
            {
                b.AppendLine($"  [{issue.Code}] {ExportValidator.ScrubLocalPaths(issue.Message)}");
                if (issue.Advice is not null)
                {
                    b.AppendLine($"      {ExportValidator.ScrubLocalPaths(issue.Advice)}");
                }
            }
        }

        var byKind = validation.Packaged.GroupBy(a => a.Kind).OrderBy(g => g.Key).ToList();
        b.AppendLine();
        b.AppendLine("Packaged project files");
        foreach (var group in byKind)
        {
            b.AppendLine($"  {group.Key,-10} {group.Count(),5} files  {Size(group.Sum(a => a.Size)),10}");
        }

        if (validation.Left.Count > 0)
        {
            b.AppendLine();
            b.AppendLine($"Not packaged ({validation.Left.Count})");
            foreach (var group in validation.Left.GroupBy(l => l.Reason))
            {
                b.AppendLine($"  {group.Key}: {group.Count()}");
                foreach (var (path, _) in group.Take(group.Key == ExportValidator.LeftSourceModel ? 5 : 200))
                {
                    b.AppendLine($"    {path}");
                }

                if (group.Key == ExportValidator.LeftSourceModel && group.Count() > 5)
                {
                    b.AppendLine($"    … and {group.Count() - 5} more (each is in the game as Cooked/<path>.wiskomodel)");
                }
            }
        }

        if (validation.Catalog is { } catalog)
        {
            var rootLeft = catalog.RootEntries.Where(e => !ExportValidator.GameRootFiles.Contains(e, StringComparer.OrdinalIgnoreCase)).ToList();
            if (rootLeft.Count > 0)
            {
                b.AppendLine();
                b.AppendLine("Project files that never go into a game (editor data, your own saves, settings)");
                b.AppendLine("  " + string.Join(", ", rootLeft));
            }
        }

        b.AppendLine();
        b.AppendLine("This export is not code-signed: Windows SmartScreen may warn players until the game builds a reputation.");
        b.AppendLine("Same-computer checks are not clean-computer verification; see WISKO-EXPORT-HUMAN-TEST-GUIDE.md.");
        return b.ToString();
    }

    public static string Json(ExportResult result, ExportEnvironment environment, DateTimeOffset started)
    {
        var validation = result.Validation!;
        var settings = validation.Settings;
        var manifest = new
        {
            Format = "wisko-export-report",
            FormatVersion = 1,
            Result = result.Succeeded ? "exported" : result.Cancelled ? "cancelled" : "failed",
            Failure = result.Failure is null ? null : ExportValidator.ScrubLocalPaths(result.Failure),
            StartedUtc = started.UtcDateTime.ToString("o", CultureInfo.InvariantCulture),
            DurationSeconds = global::System.Math.Round(result.Duration.TotalSeconds, 2),
            Editor = new { Version = environment.EditorVersion },
            Runtime = new
            {
                EngineVersion = environment.Template?.EngineVersion,
                DotnetVersion = environment.Template?.DotnetVersion,
                Rid = "win-x64",
                NativeLibraries = environment.Template?.Files.Where(f => f.Path.StartsWith("Runtime/", StringComparison.Ordinal)
                                                                        && f.Path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                                                                        && f.Path.Count(c => c == '/') == 1
                                                                        && NativeNames.Contains(f.Path[8..]))
                    .Select(f => new { f.Path, f.Sha256 }),
                VisualCppRuntimeRequired = false
            },
            Project = new { Id = validation.Project?.Id },
            Game = new
            {
                settings.GameId,
                settings.Name,
                settings.ExecutableName,
                settings.Version,
                settings.Publisher,
                Platform = settings.Platform,
                Configuration = settings.Configuration.ToString(),
                Content = settings.Content.ToString(),
                settings.IncludeSourceModels,
                SettingsSha256 = GameExporter.SettingsFingerprint(settings)
            },
            Outputs = new
            {
                GameFolder = result.Succeeded ? new { Name = settings.ExecutableName, Files = result.FolderFiles, Bytes = result.FolderBytes } : null,
                Zip = result.ZipPath is null ? null : new { Name = Path.GetFileName(result.ZipPath), Bytes = result.ZipBytes, Sha256 = HashOrNull(result.ZipPath) },
                Installer = result.InstallerPath is null ? null : new { Name = Path.GetFileName(result.InstallerPath), Bytes = result.InstallerBytes, Sha256 = HashOrNull(result.InstallerPath) },
                BuildDescription = result.Succeeded ? "Content/" + GameExporter.BuildFileName : null
            },
            Models = new { Cooked = result.CookedModels, SourceBytes = result.ModelSourceBytes, CookedBytes = result.ModelCookedBytes },
            Packaged = validation.Packaged.GroupBy(a => a.Kind.ToString()).OrderBy(g => g.Key, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => new { Files = g.Count(), Bytes = g.Sum(a => a.Size) }),
            NotPackaged = validation.Left.Select(l => new { l.Path, l.Reason }),
            Issues = result.Issues.Select(i => new
            {
                Severity = i.Severity.ToString(),
                i.Code,
                i.Subject,
                Message = ExportValidator.ScrubLocalPaths(i.Message)
            }),
            Steps = result.Steps.Select(s => new { s.Step, Seconds = global::System.Math.Round(s.Time.TotalSeconds, 3) })
        };
        return JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
    }

    private static readonly HashSet<string> NativeNames = new(StringComparer.OrdinalIgnoreCase) { "glfw3.dll", "lua54.dll" };

    private static string? HashOrNull(string path) => File.Exists(path) ? PlayerRuntimeTemplate.Sha256Of(path) : null;
}
