using System.Text.Json;
using System.Text.Json.Serialization;
using Wisko.Engine.Platform;

namespace Wisko.Engine.Workspaces;

/// <summary>
/// This computer's workspace choice: <c>workspace.json</c> in Wisko's per-computer folder (%LOCALAPPDATA%\Wisko, beside
/// the editor preferences). It holds the chosen workspace and the recently used ones, never a project's data. Reading
/// never throws: a missing file means "not chosen yet"; an unreadable one is reported and replaced only when the
/// developer chooses again; one from a newer Wisko is left as it is (nothing is saved this session).
/// </summary>
public sealed class WorkspacePreferences
{
    public const string FileName = "workspace.json";
    public const int CurrentFormatVersion = 1;
    private const int MaxRecent = 8;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private WorkspacePreferences(string path)
    {
        Path = path;
    }

    public string Path { get; }

    /// <summary>The chosen workspace's folder; null until the developer has chosen one.</summary>
    public string? Workspace { get; private set; }

    /// <summary>Workspaces used before, most recent first (the current one included).</summary>
    public IReadOnlyList<string> Recent => _recent;

    /// <summary>Why the file could not be used, for the hub; null when it was fine or missing.</summary>
    public string? Problem { get; private set; }

    /// <summary>False when the file is from a newer Wisko: it is never overwritten.</summary>
    public bool IsWritable { get; private set; } = true;

    private readonly List<string> _recent = [];

    public static string DefaultPath() => System.IO.Path.Combine(Graphics.EditorGraphicsPreferences.DefaultFolder(), FileName);

    public static WorkspacePreferences Load(string path)
    {
        var preferences = new WorkspacePreferences(path);
        try
        {
            if (!File.Exists(path))
            {
                return preferences;
            }

            var dto = JsonSerializer.Deserialize<Dto>(File.ReadAllBytes(path), JsonOptions);
            if (dto is null)
            {
                preferences.Problem = "the workspace setting file is empty";
                return preferences;
            }

            if (dto.FormatVersion > CurrentFormatVersion)
            {
                preferences.Problem = $"the workspace setting was saved by a newer Wisko (format {dto.FormatVersion}); it is left as it is";
                preferences.IsWritable = false;
            }

            preferences.Workspace = WorkspacePaths.TryFull(dto.Workspace);
            foreach (var recent in dto.Recent ?? [])
            {
                if (WorkspacePaths.TryFull(recent) is { } full && !preferences._recent.Any(r => WorkspacePaths.Same(r, full)))
                {
                    preferences._recent.Add(full);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            preferences.Problem = $"the workspace setting couldn't be read ({ex.Message})";
        }

        return preferences;
    }

    /// <summary>Makes <paramref name="workspace"/> this computer's workspace and saves the file (atomically).</summary>
    public bool TryChoose(string workspace, out string? error)
    {
        if (!IsWritable)
        {
            error = Problem;
            return false;
        }

        var full = WorkspacePaths.TryFull(workspace);
        if (full is null)
        {
            error = "not a full folder path";
            return false;
        }

        var previous = Workspace;
        var previousRecent = _recent.ToList();
        Workspace = full;
        _recent.RemoveAll(r => WorkspacePaths.Same(r, full));
        _recent.Insert(0, full);
        if (_recent.Count > MaxRecent)
        {
            _recent.RemoveRange(MaxRecent, _recent.Count - MaxRecent);
        }

        var dto = new Dto { FormatVersion = CurrentFormatVersion, Workspace = full, Recent = _recent.ToList() };
        if (!AtomicFile.TryWriteAllText(Path, JsonSerializer.Serialize(dto, JsonOptions), out error))
        {
            Workspace = previous;
            _recent.Clear();
            _recent.AddRange(previousRecent);
            return false;
        }

        Problem = null;
        return true;
    }

    private sealed class Dto
    {
        public int FormatVersion { get; set; }

        public string? Workspace { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? Recent { get; set; }
    }
}
