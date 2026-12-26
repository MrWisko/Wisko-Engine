using Wisko.Engine.Assets;
using Wisko.Engine.Audio;

namespace Wisko.Engine.Workspaces;

/// <summary>A reusable file in the workspace's library.</summary>
public sealed record LibraryAsset(WorkspaceArea Area, string FullPath, string Relative, long Size, DateTime ModifiedUtc)
{
    public string Name => Path.GetFileName(FullPath);

    public string Extension => Path.GetExtension(FullPath).TrimStart('.').ToUpperInvariant();
}

public enum LibraryConflictKind
{
    /// <summary>The project has no file of that name: it is copied under it.</summary>
    None,

    /// <summary>The project has this very file already (same bytes): it is used, nothing is copied.</summary>
    Identical,

    /// <summary>The project has a different file of that name: the developer chooses (keep both, or use the project's).</summary>
    Different
}

/// <summary>What adding a library file to a project would meet: the project path it would take, and any file already there.</summary>
public sealed record LibraryConflict(LibraryConflictKind Kind, string TargetPath, string? ExistingPath);

/// <summary>The developer's answer to a <see cref="LibraryConflictKind.Different"/> conflict.</summary>
public enum LibraryConflictChoice
{
    /// <summary>Copy the library file under a free name ("Name 2", "Name-2"): both stay.</summary>
    KeepBoth,

    /// <summary>Use the file the project already has; copy nothing.</summary>
    UseExisting
}

/// <summary>
/// The workspace's reusable resources: the Models, Textures, Audio, Scripts and Animations folders and
/// their subfolders. Listing reads only; links and dot folders are skipped. Adding a file to a project always copies it
/// into the project (through the importer Wisko already uses for that kind: textures, sounds, scripts here; models and
/// animations through the editor's model import), so the project refers to its own copy by a project-relative path and
/// never to the workspace. A project file is never overwritten: a different file of the same name is reported first.
/// </summary>
public static class WorkspaceLibrary
{
    public const int MaxListed = 5000;

    public static IReadOnlyList<string> ExtensionsOf(WorkspaceArea area) => area switch
    {
        WorkspaceArea.Models => ProjectModelImporter.SupportedExtensions,
        WorkspaceArea.Animations => [".glb", ".gltf", ".fbx"],
        WorkspaceArea.Textures => ProjectTextureImporter.Extensions.Select(e => "." + e).ToArray(),
        WorkspaceArea.Audio => [".wav", ".ogg", ".mp3"],
        WorkspaceArea.Scripts => [ProjectAssetPaths.ScriptExtension],
        _ => []
    };

    public static bool IsModelArea(WorkspaceArea area) => area is WorkspaceArea.Models or WorkspaceArea.Animations;

    /// <summary>The library files of <paramref name="area"/> (subfolders included), by relative path; at most <see cref="MaxListed"/>.</summary>
    public static List<LibraryAsset> Scan(WorkspaceFolder workspace, WorkspaceArea area, CancellationToken cancel = default)
    {
        var assets = new List<LibraryAsset>();
        var extensions = ExtensionsOf(area);
        var root = workspace.PathOf(area);
        if (extensions.Count == 0)
        {
            return assets;
        }

        void Walk(DirectoryInfo directory, string prefix, int depth)
        {
            if (depth > 12 || assets.Count >= MaxListed)
            {
                return;
            }

            List<FileSystemInfo> entries;
            try
            {
                entries = directory.EnumerateFileSystemInfos().ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return;
            }

            foreach (var entry in entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
            {
                cancel.ThrowIfCancellationRequested();
                if (entry.Name.StartsWith('.') || WorkspacePaths.IsLink(entry))
                {
                    continue;
                }

                if (entry is DirectoryInfo child)
                {
                    Walk(child, prefix + child.Name + "/", depth + 1);
                }
                else if (entry is FileInfo file && extensions.Contains(file.Extension, StringComparer.OrdinalIgnoreCase))
                {
                    assets.Add(new LibraryAsset(area, file.FullName, prefix + file.Name, file.Length, file.LastWriteTimeUtc));
                    if (assets.Count >= MaxListed)
                    {
                        return;
                    }
                }
            }
        }

        try
        {
            var directory = new DirectoryInfo(root);
            if (directory.Exists && !WorkspacePaths.IsLink(directory))
            {
                Walk(directory, string.Empty, 0);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[Library] Could not list {root}: {ex.Message}");
        }

        return assets;
    }

    /// <summary>The assets whose name or folder contains every word of <paramref name="search"/> (case ignored).</summary>
    public static List<LibraryAsset> Filter(IEnumerable<LibraryAsset> assets, string? search, string? extension = null)
    {
        var words = (search ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return assets.Where(asset =>
                (extension is null || string.Equals(asset.Extension, extension.TrimStart('.'), StringComparison.OrdinalIgnoreCase))
                && words.All(word => asset.Relative.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    /// <summary>
    /// The project path a library file takes when added, and what is there now: nothing, the same file, or a different
    /// one. Models and animations: the model's folder in Assets/Models and its main file.
    /// </summary>
    public static LibraryConflict CheckConflict(LibraryAsset asset, string projectRoot)
    {
        var target = TargetPath(asset);
        var full = Path.Combine(projectRoot, target.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(full))
        {
            if (IsModelArea(asset.Area) && Directory.Exists(Path.GetDirectoryName(full)))
            {
                // The model's folder name is taken by another model: it would be imported beside it under a numbered name.
                return new LibraryConflict(LibraryConflictKind.Different, target, Path.GetDirectoryName(target)!.Replace('\\', '/'));
            }

            return new LibraryConflict(LibraryConflictKind.None, target, null);
        }

        return SameBytes(asset.FullPath, full)
            ? new LibraryConflict(LibraryConflictKind.Identical, target, target)
            : new LibraryConflict(LibraryConflictKind.Different, target, target);
    }

    /// <summary>Where the file would go in the project under its own name (the importers' naming).</summary>
    public static string TargetPath(LibraryAsset asset)
    {
        var stem = Path.GetFileNameWithoutExtension(asset.FullPath);
        var extension = Path.GetExtension(asset.FullPath).ToLowerInvariant();
        return asset.Area switch
        {
            WorkspaceArea.Textures => $"{ProjectTextureImporter.Folder}/{ProjectTextureImporter.SafeName(stem)}{extension}",
            WorkspaceArea.Audio => $"Assets/Sounds/{stem}{extension}",
            WorkspaceArea.Scripts => $"{ProjectAssetPaths.ScriptsFolder}/{ProjectScriptAssets.ToScriptFileName(stem)}{ProjectAssetPaths.ScriptExtension}",
            _ => $"{ProjectAssetPaths.AssetsFolder}/Models/{ProjectAssetPaths.ToSafeName(stem)}/{Path.GetFileName(asset.FullPath)}"
        };
    }

    /// <summary>
    /// Adds a texture, sound or script to the project (models and animations go through the editor's model import).
    /// <paramref name="choice"/> answers a <see cref="LibraryConflictKind.Different"/> conflict. Returns the project path
    /// the project now uses. The library file is only read; no project file is ever overwritten.
    /// </summary>
    public static bool TryAdd(LibraryAsset asset, string projectRoot, LibraryConflictChoice choice, out string projectPath, out string? error)
    {
        projectPath = string.Empty;
        error = null;
        if (IsModelArea(asset.Area))
        {
            error = "Models are added through the editor's model import.";
            return false;
        }

        if (!File.Exists(asset.FullPath))
        {
            error = "The file is no longer in the library.";
            return false;
        }

        var conflict = CheckConflict(asset, projectRoot);
        if (conflict.Kind == LibraryConflictKind.Identical || (conflict.Kind == LibraryConflictKind.Different && choice == LibraryConflictChoice.UseExisting))
        {
            projectPath = conflict.ExistingPath!;
            return true;
        }

        try
        {
            switch (asset.Area)
            {
                case WorkspaceArea.Textures:
                    if (!ProjectTextureImporter.TryImport(asset.FullPath, projectRoot, out projectPath, out var textureError))
                    {
                        error = textureError;
                        return false;
                    }

                    return true;
                case WorkspaceArea.Audio:
                    if (!AudioEngine.TryImport(asset.FullPath, projectRoot, out var soundPath, out error) || soundPath is null)
                    {
                        return false;
                    }

                    projectPath = soundPath;
                    return true;
                case WorkspaceArea.Scripts:
                    if (!ProjectScriptAssets.TryAddExistingScript(projectRoot, asset.FullPath, out var reference, out _, out error) || reference is null)
                    {
                        return false;
                    }

                    projectPath = reference.AssetPath;
                    return true;
                default:
                    error = "That kind of file can't be added here.";
                    return false;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Copies files into a library folder (Add Files): each under its own name, or a free one when a different file
    /// has it; an identical file already there is not copied again. Returns how many were copied.
    /// </summary>
    public static int TryAddFiles(WorkspaceFolder workspace, WorkspaceArea area, IEnumerable<string> files, out List<string> problems)
    {
        problems = [];
        var folder = workspace.PathOf(area);
        var copied = 0;
        if (!workspace.IsAvailable)
        {
            problems.Add($"The workspace folder {workspace.Root} isn't available.");
            return 0;
        }

        foreach (var file in files)
        {
            try
            {
                if (!ExtensionsOf(area).Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                {
                    problems.Add($"{Path.GetFileName(file)}: not a {area.ToString().ToLowerInvariant()} file Wisko imports");
                    continue;
                }

                Directory.CreateDirectory(folder);
                var name = Path.GetFileName(file);
                var target = Path.Combine(folder, name);
                for (var n = 2; File.Exists(target); n++)
                {
                    if (SameBytes(file, target))
                    {
                        target = string.Empty;
                        break;
                    }

                    target = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} {n}{Path.GetExtension(name)}");
                }

                if (target.Length == 0)
                {
                    continue;
                }

                using (var input = File.OpenRead(file))
                {
                    Platform.AtomicFile.WriteNew(target, stream => input.CopyTo(stream));
                }

                copied++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add($"{Path.GetFileName(file)}: {ex.Message}");
            }
        }

        return copied;
    }

    /// <summary>Short facts about a library file for the panel (size, date, and for scripts their first comment).</summary>
    public static IReadOnlyList<string> Describe(LibraryAsset asset)
    {
        var lines = new List<string>
        {
            $"{asset.Extension}, {WorkspaceLocation.FormatBytes(asset.Size)}, changed {asset.ModifiedUtc.ToLocalTime():yyyy-MM-dd HH:mm}"
        };
        try
        {
            if (asset.Area == WorkspaceArea.Scripts && asset.Size < 1 << 20)
            {
                var text = File.ReadLines(asset.FullPath).Take(400).ToList();
                var comment = text.FirstOrDefault(l => l.TrimStart().StartsWith("--", StringComparison.Ordinal))?.Trim().TrimStart('-').Trim();
                lines.Add($"{text.Count}{(text.Count == 400 ? "+" : string.Empty)} lines");
                if (!string.IsNullOrEmpty(comment))
                {
                    lines.Add(comment.Length > 80 ? comment[..80] + "..." : comment);
                }
            }
            else if (IsModelArea(asset.Area) && string.Equals(Path.GetExtension(asset.FullPath), ".gltf", StringComparison.OrdinalIgnoreCase))
            {
                lines.Add("glTF: its .bin and texture files beside it are copied with it");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return lines;
    }

    private static bool SameBytes(string a, string b)
    {
        try
        {
            var infoA = new FileInfo(a);
            var infoB = new FileInfo(b);
            return infoA.Length == infoB.Length && FolderCopy.HashFile(a) == FolderCopy.HashFile(b);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
