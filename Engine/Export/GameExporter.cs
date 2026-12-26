using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Wisko.Engine.Assets;
using Wisko.Engine.Runtime;

namespace Wisko.Engine.Export;

/// <summary>Where an export is: the step, how far (0 to 1 over the whole export) and a short detail.</summary>
public sealed record ExportProgress(string Step, double Fraction, string? Detail = null);

/// <summary>One export: the project, its settings and whether existing results may be replaced.</summary>
public sealed record ExportRequest(string ProjectFolder, ExportSettings Settings, bool ReplaceExisting);

/// <summary>How an export ended, with everything the report shows.</summary>
public sealed class ExportResult
{
    public bool Succeeded { get; init; }

    public bool Cancelled { get; init; }

    /// <summary>Why it did not succeed (null when it did).</summary>
    public string? Failure { get; init; }

    public ExportValidation? Validation { get; init; }

    public IReadOnlyList<ExportIssue> Issues { get; init; } = [];

    public string? GameFolder { get; init; }

    public string? Executable { get; init; }

    public string? ZipPath { get; init; }

    public string? InstallerPath { get; init; }

    /// <summary>The human-readable report (Export Reports folder), when one was written.</summary>
    public string? ReportPath { get; init; }

    public string? ReportJsonPath { get; init; }

    public TimeSpan Duration { get; init; }

    public long FolderBytes { get; init; }

    public int FolderFiles { get; init; }

    public long? ZipBytes { get; init; }

    public long? InstallerBytes { get; init; }

    public int CookedModels { get; init; }

    public long ModelSourceBytes { get; init; }

    public long ModelCookedBytes { get; init; }

    public IReadOnlyList<(string Step, TimeSpan Time)> Steps { get; init; } = [];
}

/// <summary>
/// Exports a Wisko project as a Windows game. The export is transactional:
/// <list type="number">
/// <item>the checks run first (<see cref="ExportValidator"/>): errors stop it before anything is written;</item>
/// <item>the game is built in a staging folder next to its destination (".wisko-export-…" in the export folder): the
/// player runtime (every file's SHA-256 checked against the template), the project's game files, the cooked models
/// (each read back and compared with the original), the executable, licences and the build description;</item>
/// <item>the game folder is checked (executable, native libraries, files), then the ZIP (read back and compared) and the
/// installer are made from it;</item>
/// <item>only then do the results replace what is in the export folder: an earlier export is moved aside first and put
/// back if anything fails, then deleted.</item>
/// </list>
/// Cancelling or a failure leaves the export folder as it was (the staging folder is removed). The project is only read.
/// </summary>
public sealed class GameExporter
{
    public const string StagingPrefix = ".wisko-export-";
    public const string StagingMarker = "wisko-export-staging.json";
    public const string BuildFileName = "wisko-build.json";
    public const string ReportsFolder = "Export Reports";

    private readonly ExportEnvironment _environment;
    private readonly Action<ExportProgress>? _progress;
    private readonly List<(string Step, TimeSpan Time)> _steps = [];
    private readonly List<ExportIssue> _issues = [];
    private Stopwatch _stepWatch = new();
    private string _step = string.Empty;
    private double _stepStart;
    private double _stepWeight;

    public GameExporter(ExportEnvironment environment, Action<ExportProgress>? progress = null)
    {
        _environment = environment;
        _progress = progress;
    }

    /// <summary>Whether <paramref name="folder"/> is a game an export made (so a new export may replace it).</summary>
    public static bool IsExportedGameFolder(string folder) =>
        File.Exists(Path.Combine(folder, "Content", GameManifest.FileName)) && File.Exists(Path.Combine(folder, "Content", BuildFileName));

    /// <summary>The project's game file or asset as it is named in the game folder ("Content/Project/Assets/...").</summary>
    public static string ContentPath(string projectRelative) => "Content/" + GameManifest.DefaultProjectFolder + "/" + projectRelative;

    public ExportResult Export(ExportRequest request, CancellationToken cancel = default)
    {
        var total = Stopwatch.StartNew();
        var started = DateTimeOffset.UtcNow;
        var settings = request.Settings;
        string? staging = null;
        ExportValidation? validation = null;
        var result = new ResultBuilder();
        try
        {
            Begin("Checking the project", 0.0, 0.05);
            validation = ExportValidator.Validate(request.ProjectFolder, settings, _environment, request.ReplaceExisting, cancel);
            _issues.AddRange(validation.Issues);
            if (validation.HasErrors || validation.Plan is null || _environment.Template is null)
            {
                // No report file: an output problem may be the reason (the export folder is not one to write to).
                return Finish(result.Fail("The checks found problems: fix the errors and export again."), validation, total, started, writeReport: false);
            }

            var plan = validation.Plan;
            var template = _environment.Template;
            var project = Path.GetFullPath(request.ProjectFolder);
            Directory.CreateDirectory(plan.OutputDirectory);
            RemoveStaleStaging(plan.OutputDirectory);
            staging = CreateStaging(plan.OutputDirectory);
            var game = Path.Combine(staging, settings.ExecutableName);
            Directory.CreateDirectory(game);

            Begin("Copying the game runtime", 0.05, 0.15);
            CopyRuntime(template, game, cancel);

            Begin("Copying the game's files", 0.20, 0.10);
            var content = Path.Combine(game, "Content");
            var contentProject = Path.Combine(content, GameManifest.DefaultProjectFolder);
            var packaged = validation.Packaged.ToList();
            CopyProjectFiles(project, contentProject, packaged, cancel);

            Begin("Cooking models", 0.30, 0.35);
            var cooked = CookModels(project, contentProject, validation, packaged, cancel);
            result.CookedModels = cooked.Count;
            result.ModelSourceBytes = cooked.SourceBytes;
            result.ModelCookedBytes = cooked.CookedBytes;
            if (_issues.Any(i => i.Severity == ExportIssueSeverity.Error))
            {
                return Finish(result.Fail("Some models could not be prepared for the game (see the errors)."), validation, total, started, writeReport: true);
            }

            Begin("Writing the executable", 0.65, 0.05);
            var icons = LoadIcons(project, settings);
            WriteGameFiles(project, game, content, settings, template.EngineVersion, icons, cancel);
            var executable = Path.Combine(game, settings.ExecutableName + ".exe");
            GameExecutableWriter.Write(Path.Combine(template.Folder, template.AppHost), executable,
                new GameExecutableInfo(settings.Name, settings.ExecutableName, settings.Version, settings.Publisher, settings.Description, settings.Copyright),
                icons);

            Begin("Checking the game", 0.70, 0.05);
            var hashes = WriteBuildDescription(game, settings, template, validation, cancel);
            CheckGameFolder(game, settings, template, icons is not null);
            if (_issues.Any(i => i.Severity == ExportIssueSeverity.Error))
            {
                return Finish(result.Fail("The game folder failed its checks (see the errors)."), validation, total, started, writeReport: true);
            }

            var folderFiles = GameArchive.ListFiles(game);
            result.FolderBytes = folderFiles.Sum(f => f.Size);
            result.FolderFiles = folderFiles.Count;

            string? stagedZip = null;
            if (plan.ZipPath is not null)
            {
                Begin("Making the ZIP", 0.75, 0.10);
                stagedZip = Path.Combine(staging, Path.GetFileName(plan.ZipPath));
                GameArchive.Write(game, settings.ExecutableName, stagedZip, (done, all) => Report(all == 0 ? 1 : (double)done / all), cancel);
                var problems = GameArchive.Verify(stagedZip, settings.ExecutableName, hashes, cancel);
                if (problems.Count > 0)
                {
                    _issues.Add(new ExportIssue(ExportIssueSeverity.Error, "zip-verify", $"The ZIP does not match the game folder: {string.Join("; ", problems.Take(5))}"));
                    return Finish(result.Fail("The ZIP failed its check."), validation, total, started, writeReport: true);
                }

                result.ZipBytes = new FileInfo(stagedZip).Length;
            }

            string? stagedInstaller = null;
            if (plan.InstallerPath is not null)
            {
                Begin("Making the installer", 0.85, 0.12);
                var iconFile = icons is null ? null : Path.Combine(staging, "installer.ico");
                if (iconFile is not null)
                {
                    File.WriteAllBytes(iconFile, IconImages.EncodeIco(icons!));
                }

                stagedInstaller = InstallerBuilder.Build(_environment.InnoSetupCompiler!, settings, game, staging,
                    Path.GetFileNameWithoutExtension(plan.InstallerPath), iconFile, staging, cancel);
                result.InstallerBytes = new FileInfo(stagedInstaller).Length;
            }

            cancel.ThrowIfCancellationRequested();
            Begin("Finishing", 0.97, 0.03);
            var moves = new List<(string Staged, string Target)> { (game, plan.GameFolder) };
            if (stagedZip is not null)
            {
                moves.Add((stagedZip, plan.ZipPath!));
            }

            if (stagedInstaller is not null)
            {
                moves.Add((stagedInstaller, plan.InstallerPath!));
            }

            Commit(moves, Path.Combine(staging, "previous"), request.ReplaceExisting);
            result.GameFolder = plan.GameFolder;
            result.Executable = Path.Combine(plan.GameFolder, settings.ExecutableName + ".exe");
            result.ZipPath = stagedZip is null ? null : plan.ZipPath;
            result.InstallerPath = stagedInstaller is null ? null : plan.InstallerPath;
            result.Succeeded = true;
            return Finish(result, validation, total, started, writeReport: true);
        }
        catch (OperationCanceledException)
        {
            result.Cancelled = true;
            return Finish(result.Fail("The export was cancelled; the export folder is unchanged."), validation, total, started, writeReport: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException
                                       or System.ComponentModel.Win32Exception or JsonException or ArgumentException or NotSupportedException)
        {
            _issues.Add(new ExportIssue(ExportIssueSeverity.Error, "export-failed", ex.Message));
            return Finish(result.Fail($"The export failed: {ex.Message}"), validation, total, started, writeReport: validation?.Plan is not null);
        }
        finally
        {
            if (staging is not null)
            {
                DeleteStaging(staging);
            }
        }
    }

    // ---- Steps

    private void Begin(string step, double start, double weight)
    {
        if (_step.Length > 0)
        {
            _steps.Add((_step, _stepWatch.Elapsed));
        }

        _step = step;
        _stepStart = start;
        _stepWeight = weight;
        _stepWatch = Stopwatch.StartNew();
        _progress?.Invoke(new ExportProgress(step, start));
        Console.WriteLine($"[Export] {step}");
    }

    private void Report(double fraction, string? detail = null) =>
        _progress?.Invoke(new ExportProgress(_step, _stepStart + _stepWeight * global::System.Math.Clamp(fraction, 0, 1), detail));

    private void CopyRuntime(PlayerRuntimeTemplate template, string game, CancellationToken cancel)
    {
        var files = template.Files.Where(f => f.Path != template.AppHost).ToList();
        var total = files.Sum(f => f.Size);
        long done = 0;
        foreach (var file in files)
        {
            cancel.ThrowIfCancellationRequested();
            var target = Path.Combine(game, file.Path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var hash = CopyAndHash(template.PathOf(file), target);
            if (!string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"the game runtime is damaged ({file.Path} changed): reinstall Wisko or rebuild the runtime");
            }

            done += file.Size;
            Report(total == 0 ? 1 : (double)done / total);
        }
    }

    private static string CopyAndHash(string source, string target)
    {
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 20];
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            output.Write(buffer, 0, read);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private void CopyProjectFiles(string project, string contentProject, List<ProjectAsset> packaged, CancellationToken cancel)
    {
        Directory.CreateDirectory(contentProject);
        foreach (var name in ExportValidator.GameRootFiles)
        {
            var source = Path.Combine(project, name);
            if (File.Exists(source))
            {
                CopyAndHash(source, Path.Combine(contentProject, name));
            }
        }

        var total = packaged.Sum(f => f.Size);
        long done = 0;
        foreach (var asset in packaged)
        {
            cancel.ThrowIfCancellationRequested();
            CopyAsset(project, contentProject, asset.Path);
            done += asset.Size;
            Report(total == 0 ? 1 : (double)done / total);
        }
    }

    private static void CopyAsset(string project, string contentProject, string assetPath)
    {
        if (!ExportValidator.ProjectFile(project, assetPath, out var source))
        {
            throw new InvalidDataException($"{assetPath} is not a path inside the project");
        }

        var target = Path.Combine(contentProject, assetPath.Replace('/', Path.DirectorySeparatorChar));
        if (!ExportPaths.Under(target, contentProject))
        {
            throw new InvalidDataException($"{assetPath} would be written outside the game folder");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        CopyAndHash(source, target);
    }

    private sealed record CookSummary(int Count, long SourceBytes, long CookedBytes);

    private CookSummary CookModels(string project, string contentProject, ExportValidation validation, List<ProjectAsset> packaged, CancellationToken cancel)
    {
        var models = validation.Models;
        if (models.Count == 0)
        {
            return new CookSummary(0, 0, 0);
        }

        // Models the scene or GUI place (not only a script): a model that cannot be read there is an error.
        var placed = new HashSet<string>(validation.Catalog!.References.Where(r => !r.Source.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)).Select(r => r.Path),
            StringComparer.OrdinalIgnoreCase);
        var packagedPaths = new HashSet<string>(packaged.Select(p => p.Path), StringComparer.OrdinalIgnoreCase);
        var catalogPaths = validation.Catalog.Files.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
        using var cache = new ModelAssetCache();
        cache.SetProject(project);
        long sourceBytes = 0, cookedBytes = 0;
        var count = 0;
        for (var i = 0; i < models.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var model = models[i];
            Report((double)i / models.Count, model.Path);
            var decoded = cache.DecodeOriginal(model.Path, out var error);
            if (decoded is null)
            {
                var placedHere = placed.Contains(model.Path);
                _issues.Add(new ExportIssue(placedHere ? ExportIssueSeverity.Error : ExportIssueSeverity.Warning, "model-unreadable",
                    $"{model.Path} cannot be read: {error}.",
                    placedHere
                        ? "The scene uses it (Play Mode shows a placeholder): fix or replace the file, then export again."
                        : "Nothing in the scene uses it; the game will not have it.",
                    model.Path));
                continue;
            }

            var cookedPath = CookedModelFile.PathFor(contentProject, model.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(cookedPath)!);
            using (var file = new FileStream(cookedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                CookedModelFile.Write(file, decoded, project);
            }

            var back = CookedModelFile.ReadFile(cookedPath, project, Path.Combine(project, model.Path));
            if (!CookedModelFile.Equivalent(decoded, back, project, out var difference))
            {
                _issues.Add(new ExportIssue(ExportIssueSeverity.Error, "model-cook", $"{model.Path}: the cooked copy differs from the original ({difference}).",
                    "Please report this with the model file.", model.Path));
                continue;
            }

            // Textures the model reads from files: they go with the game too.
            foreach (var texture in decoded.Materials.SelectMany(m => m.Textures))
            {
                if (CookedModelFile.RelativeTexturePath(texture, project) is not { } relative)
                {
                    if (texture.EmbeddedIndex is null && texture.ResolvedPath is { Length: > 0 })
                    {
                        _issues.Add(new ExportIssue(ExportIssueSeverity.Warning, "model-texture-outside", $"{model.Path} uses a texture outside the project ({Path.GetFileName(texture.ResolvedPath)}).",
                            "The game will not have it: copy the texture into the model's folder and import the model again.", model.Path));
                    }

                    continue;
                }

                if (packagedPaths.Contains(relative))
                {
                    continue;
                }

                if (catalogPaths.TryGetValue(relative, out var asset))
                {
                    CopyAsset(project, contentProject, relative);
                    packaged.Add(asset);
                    packagedPaths.Add(relative);
                }
                else if (texture.ResolvedFileExists)
                {
                    _issues.Add(new ExportIssue(ExportIssueSeverity.Warning, "model-texture-outside", $"{model.Path} uses {relative}, which is not in the project's Assets folder.",
                        "The game will not have it: move the texture into Assets and import the model again.", model.Path));
                }
            }

            sourceBytes += model.Size;
            cookedBytes += new FileInfo(cookedPath).Length;
            count++;
        }

        Report(1);
        return new CookSummary(count, sourceBytes, cookedBytes);
    }

    private IReadOnlyList<RgbaImage>? LoadIcons(string project, ExportSettings settings)
    {
        if (settings.Icon is not { Length: > 0 } icon || !ExportValidator.ProjectFile(project, icon, out var full))
        {
            return null;
        }

        return IconImages.IconSet(IconImages.DecodePng(File.ReadAllBytes(full)));
    }

    private static void WriteGameFiles(string project, string game, string content, ExportSettings settings, string engineVersion, IReadOnlyList<RgbaImage>? icons,
        CancellationToken cancel)
    {
        string? iconName = null;
        if (icons is not null)
        {
            iconName = "icon.png";
            File.WriteAllBytes(Path.Combine(content, iconName), IconImages.EncodePng(icons[0]));
        }

        var startup = settings.Startup;
        if (startup.SplashImage is { Length: > 0 } splash && ExportValidator.ProjectFile(project, splash, out var splashFile))
        {
            CopyAndHash(splashFile, Path.Combine(content, "splash.png"));
            startup = startup with { SplashImage = "splash.png" };
        }
        else
        {
            startup = startup with { SplashImage = null };
        }

        if (string.IsNullOrWhiteSpace(startup.WindowTitle))
        {
            startup = startup with { WindowTitle = settings.Name };
        }

        var manifest = new GameManifest
        {
            GameId = settings.GameId,
            Name = settings.Name,
            Version = settings.Version,
            Publisher = settings.Publisher,
            Description = settings.Description,
            Copyright = settings.Copyright,
            EngineVersion = engineVersion,
            Configuration = settings.Configuration,
            DiagnosticLogging = settings.DiagnosticLogging,
            Icon = iconName,
            Display = settings.Display,
            Startup = startup
        };
        cancel.ThrowIfCancellationRequested();
        File.WriteAllText(Path.Combine(content, GameManifest.FileName), manifest.ToJson());

        if (settings.LicenseFile is { Length: > 0 } license && ExportValidator.ProjectFile(project, license, out var licenseFile))
        {
            var folder = Path.Combine(game, "Licenses", settings.ExecutableName);
            Directory.CreateDirectory(folder);
            CopyAndHash(licenseFile, Path.Combine(folder, Path.GetFileName(licenseFile)));
        }
    }

    /// <summary>Content/wisko-build.json: what the game is and every file's size and SHA-256 (no paths of this computer, no times).</summary>
    private static Dictionary<string, string> WriteBuildDescription(string game, ExportSettings settings, PlayerRuntimeTemplate template, ExportValidation validation,
        CancellationToken cancel)
    {
        var files = new List<object>();
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (relative, full, size) in GameArchive.ListFiles(game))
        {
            cancel.ThrowIfCancellationRequested();
            var hash = PlayerRuntimeTemplate.Sha256Of(full);
            hashes[relative] = hash;
            files.Add(new { Path = relative, Size = size, Sha256 = hash });
        }

        var description = new
        {
            Format = "wisko-build",
            FormatVersion = 1,
            settings.GameId,
            settings.Name,
            settings.Version,
            settings.Publisher,
            EngineVersion = template.EngineVersion,
            DotnetVersion = template.DotnetVersion,
            Platform = settings.Platform,
            Configuration = settings.Configuration.ToString(),
            Content = settings.Content.ToString(),
            ProjectId = validation.Project?.Id,
            SettingsSha256 = SettingsFingerprint(settings),
            Files = files
        };
        var json = JsonSerializer.Serialize(description, new JsonSerializerOptions { WriteIndented = true });
        var path = Path.Combine(game, "Content", BuildFileName);
        File.WriteAllText(path, json);
        hashes["Content/" + BuildFileName] = PlayerRuntimeTemplate.Sha256Of(path);
        return hashes;
    }

    /// <summary>The settings' SHA-256 without the output folder (a path of this computer): the same settings, the same value.</summary>
    public static string SettingsFingerprint(ExportSettings settings) =>
        Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes((settings with { OutputDirectory = string.Empty }).ToJson())));

    private void CheckGameFolder(string game, ExportSettings settings, PlayerRuntimeTemplate template, bool hasIcon)
    {
        var exePath = Path.Combine(game, settings.ExecutableName + ".exe");
        var exe = PeFile.Read(exePath);
        if (exe.Machine != PeFile.MachineX64 || exe.Subsystem != PeFile.SubsystemGui)
        {
            _issues.Add(new ExportIssue(ExportIssueSeverity.Error, "exe-check", "The executable is not a 64-bit Windows program."));
        }

        var appPath = GameExecutableWriter.ReadAppPath(File.ReadAllBytes(exePath), File.ReadAllBytes(Path.Combine(template.Folder, template.AppHost)));
        if (appPath != GameExecutableWriter.PlayerAppPath)
        {
            _issues.Add(new ExportIssue(ExportIssueSeverity.Error, "exe-check", "The executable does not start the game's player."));
        }

        var resources = exe.Resources();
        if (!resources.Any(r => r.Type == "16") || !resources.Any(r => r.Type == "24") || hasIcon && !resources.Any(r => r.Type == "14"))
        {
            _issues.Add(new ExportIssue(ExportIssueSeverity.Error, "exe-check", "The executable is missing its version, manifest or icon."));
        }

        var runtime = Path.Combine(game, "Runtime");
        foreach (var problem in NativeDependencyProblems(runtime))
        {
            _issues.Add(new ExportIssue(ExportIssueSeverity.Error, "native-dependency", problem,
                "Players without it could not start the game: rebuild the game runtime (scripts\\build-player-runtime.ps1)."));
        }

        if (!File.Exists(Path.Combine(game, "Content", "Project", "Scene.json")) || !File.Exists(Path.Combine(game, "Content", GameManifest.FileName)))
        {
            _issues.Add(new ExportIssue(ExportIssueSeverity.Error, "content-check", "The game folder has no scene or no game description."));
        }
        else if (GameManifest.Load(Path.Combine(game, "Content", GameManifest.FileName), out var manifestProblem) is null)
        {
            _issues.Add(new ExportIssue(ExportIssueSeverity.Error, "content-check", $"The game description cannot be read back: {manifestProblem}."));
        }
    }

    /// <summary>
    /// Native libraries in <paramref name="runtime"/> that import a DLL which is neither part of Windows nor in the folder
    /// (the Visual C++ runtime, for example). Empty when a player needs nothing but Windows.
    /// </summary>
    public static List<string> NativeDependencyProblems(string runtime)
    {
        var problems = new List<string>();
        var present = new HashSet<string>(Directory.EnumerateFiles(runtime).Select(Path.GetFileName).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(runtime).Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                     .Order(StringComparer.Ordinal))
        {
            PeFile pe;
            try
            {
                pe = PeFile.Read(file);
            }
            catch (InvalidDataException)
            {
                problems.Add($"{Path.GetFileName(file)} is not a Windows library");
                continue;
            }

            if (pe.IsManaged)
            {
                continue;
            }

            foreach (var dll in pe.ImportedDlls())
            {
                if (present.Contains(dll) || PeFile.IsWindowsSystemDll(dll))
                {
                    continue;
                }

                problems.Add(PeFile.IsVisualCppRuntimeDll(dll)
                    ? $"{Path.GetFileName(file)} needs the Microsoft Visual C++ runtime ({dll}), which Windows does not include"
                    : $"{Path.GetFileName(file)} needs {dll}, which is neither part of Windows nor in the game");
            }
        }

        return problems;
    }

    // ---- Staging and commit

    private static string CreateStaging(string output)
    {
        var folder = Path.Combine(output, StagingPrefix + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(folder);
        var attributes = File.GetAttributes(folder);
        File.SetAttributes(folder, attributes | FileAttributes.Hidden);
        File.WriteAllText(Path.Combine(folder, StagingMarker),
            JsonSerializer.Serialize(new { ProcessId = Environment.ProcessId, Started = DateTimeOffset.UtcNow }));
        return folder;
    }

    /// <summary>Removes staging folders an export that ended abruptly left behind (theirs only: name, marker, process gone).</summary>
    public static void RemoveStaleStaging(string output)
    {
        foreach (var folder in Directory.EnumerateDirectories(output, StagingPrefix + "*"))
        {
            var marker = Path.Combine(folder, StagingMarker);
            if (!File.Exists(marker) || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            try
            {
                using var json = JsonDocument.Parse(File.ReadAllBytes(marker));
                var pid = json.RootElement.GetProperty("ProcessId").GetInt32();
                if (pid == Environment.ProcessId || IsRunning(pid))
                {
                    continue;
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or KeyNotFoundException or InvalidOperationException)
            {
                // An unreadable marker: still ours by name and marker; old enough to be abandoned?
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(marker) < TimeSpan.FromDays(1))
                {
                    continue;
                }
            }

            DeleteStaging(folder);
        }
    }

    private static bool IsRunning(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static void DeleteStaging(string folder)
    {
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    // .NET deletes links inside without following them.
                    Directory.Delete(folder, recursive: true);
                }

                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 5)
                {
                    Console.WriteLine($"[Export] The staging folder could not be removed ({ex.Message}); the next export removes it.");
                    return;
                }

                Thread.Sleep(200 * attempt);
            }
        }
    }

    /// <summary>
    /// Moves the staged results into place. An existing target is moved into <paramref name="backup"/> first; if any
    /// move fails, everything done is undone (new results back out, earlier ones back in) and the error is thrown.
    /// </summary>
    private static void Commit(List<(string Staged, string Target)> moves, string backup, bool replace)
    {
        var done = new List<(string From, string To)>();
        try
        {
            foreach (var (staged, target) in moves)
            {
                if (File.Exists(target) || Directory.Exists(target))
                {
                    if (!replace)
                    {
                        throw new IOException($"{Path.GetFileName(target)} appeared in the export folder during the export; nothing was replaced");
                    }

                    Directory.CreateDirectory(backup);
                    var aside = Path.Combine(backup, Path.GetFileName(target));
                    Move(target, aside);
                    done.Add((target, aside));
                }

                Move(staged, target);
                done.Add((staged, target));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            for (var i = done.Count - 1; i >= 0; i--)
            {
                try
                {
                    Move(done[i].To, done[i].From);
                }
                catch (Exception undo) when (undo is IOException or UnauthorizedAccessException)
                {
                    Console.WriteLine($"[Export] Could not undo a move ({undo.Message}): {done[i].To}");
                }
            }

            var inUse = ex is UnauthorizedAccessException || ex.HResult is unchecked((int)0x80070020) or unchecked((int)0x80070005);
            throw new IOException(inUse
                ? $"An earlier export could not be replaced: a file in it is in use (is the game or a folder window open?). Nothing was changed. ({ex.Message})"
                : $"The export could not be put in place; nothing was changed. ({ex.Message})", ex);
        }
    }

    private static void Move(string from, string to)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (Directory.Exists(from))
                {
                    Directory.Move(from, to);
                }
                else
                {
                    File.Move(from, to);
                }

                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < 4)
            {
                // An antivirus or indexer may hold a new file for a moment.
                Thread.Sleep(250 * attempt);
            }
        }
    }

    // ---- Result and report

    private sealed class ResultBuilder
    {
        public bool Succeeded;
        public bool Cancelled;
        public string? Failure;
        public string? GameFolder;
        public string? Executable;
        public string? ZipPath;
        public string? InstallerPath;
        public long FolderBytes;
        public int FolderFiles;
        public long? ZipBytes;
        public long? InstallerBytes;
        public int CookedModels;
        public long ModelSourceBytes;
        public long ModelCookedBytes;

        public ResultBuilder Fail(string failure)
        {
            Succeeded = false;
            Failure = failure;
            return this;
        }
    }

    private ExportResult Finish(ResultBuilder builder, ExportValidation? validation, Stopwatch total, DateTimeOffset started, bool writeReport)
    {
        if (_step.Length > 0)
        {
            _steps.Add((_step, _stepWatch.Elapsed));
            _step = string.Empty;
        }

        var result = new ExportResult
        {
            Succeeded = builder.Succeeded,
            Cancelled = builder.Cancelled,
            Failure = builder.Succeeded ? null : builder.Failure,
            Validation = validation,
            Issues = _issues.ToList(),
            GameFolder = builder.GameFolder,
            Executable = builder.Executable,
            ZipPath = builder.ZipPath,
            InstallerPath = builder.InstallerPath,
            Duration = total.Elapsed,
            FolderBytes = builder.FolderBytes,
            FolderFiles = builder.FolderFiles,
            ZipBytes = builder.ZipBytes,
            InstallerBytes = builder.InstallerBytes,
            CookedModels = builder.CookedModels,
            ModelSourceBytes = builder.ModelSourceBytes,
            ModelCookedBytes = builder.ModelCookedBytes,
            Steps = _steps.ToList()
        };

        if (writeReport && validation?.Plan is { } plan)
        {
            try
            {
                var (text, json) = ExportReport.Write(plan.OutputDirectory, result, _environment, started);
                result = Clone(result, text, json);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.WriteLine($"[Export] The report could not be written: {ex.Message}");
            }
        }

        _progress?.Invoke(new ExportProgress(result.Succeeded ? "Done" : result.Cancelled ? "Cancelled" : "Failed", 1.0));
        Console.WriteLine($"[Export] {(result.Succeeded ? "Exported" : result.Cancelled ? "Cancelled" : "Failed")} in {result.Duration.TotalSeconds:0.0} s"
                          + (result.Failure is null ? string.Empty : $": {result.Failure}"));
        return result;
    }

    private static ExportResult Clone(ExportResult r, string report, string json) => new()
    {
        Succeeded = r.Succeeded,
        Cancelled = r.Cancelled,
        Failure = r.Failure,
        Validation = r.Validation,
        Issues = r.Issues,
        GameFolder = r.GameFolder,
        Executable = r.Executable,
        ZipPath = r.ZipPath,
        InstallerPath = r.InstallerPath,
        ReportPath = report,
        ReportJsonPath = json,
        Duration = r.Duration,
        FolderBytes = r.FolderBytes,
        FolderFiles = r.FolderFiles,
        ZipBytes = r.ZipBytes,
        InstallerBytes = r.InstallerBytes,
        CookedModels = r.CookedModels,
        ModelSourceBytes = r.ModelSourceBytes,
        ModelCookedBytes = r.ModelCookedBytes,
        Steps = r.Steps
    };
}
