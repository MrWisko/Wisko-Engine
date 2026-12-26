using System.Security.Cryptography;
using Wisko.Engine.Platform;
using Wisko.Engine.Runtime;

namespace Wisko.Engine.Export;

/// <summary>
/// The files an export uses besides the game's own (its icon, splash image and licence) must be inside the project, so
/// the project folder alone describes the game and every export of it. A file chosen in the Export Game window that is
/// already in the project is used where it is; one from elsewhere is copied into <see cref="Folder"/> (an identical
/// copy already there is reused; a different file of the same name is never overwritten).
/// </summary>
public static class ExportProjectFiles
{
    /// <summary>Where files chosen from outside the project are copied (project-relative).</summary>
    public const string Folder = "Assets/Export";

    private const long MaxBytes = 64L * 1024 * 1024;

    /// <summary>The project-relative path (forward slashes) of <paramref name="path"/> when it is inside the project.</summary>
    public static string? RelativeInProject(string projectRoot, string path)
    {
        var root = Path.GetFullPath(projectRoot);
        var full = Path.GetFullPath(path);
        if (!ExportPaths.Under(full, root))
        {
            return null;
        }

        var relative = Path.GetRelativePath(root, full).Replace('\\', '/');
        return GameManifest.IsPlainRelativePath(relative) ? relative : null;
    }

    /// <summary>
    /// <paramref name="source"/> as a project-relative path: as it is when inside the project, else copied into
    /// <see cref="Folder"/>. False with the reason when it cannot be read or copied.
    /// </summary>
    public static bool TryBringIntoProject(string projectRoot, string source, out string relative, out string? error)
    {
        relative = string.Empty;
        error = null;
        try
        {
            var info = new FileInfo(source);
            if (!info.Exists)
            {
                error = "the file does not exist";
                return false;
            }

            if (info.Length > MaxBytes)
            {
                error = "the file is larger than 64 MB";
                return false;
            }

            if (RelativeInProject(projectRoot, source) is { } inside)
            {
                relative = inside;
                return true;
            }

            var bytes = File.ReadAllBytes(source);
            var folder = Path.Combine(Path.GetFullPath(projectRoot), Folder.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(folder);
            var stem = SafeStem(Path.GetFileNameWithoutExtension(info.Name));
            var extension = SafeExtension(info.Extension);
            var hash = SHA256.HashData(bytes);
            for (var n = 1; n < 1000; n++)
            {
                var name = n == 1 ? stem + extension : $"{stem} ({n}){extension}";
                var target = Path.Combine(folder, name);
                if (File.Exists(target))
                {
                    // The same file chosen again: use the copy already there.
                    if (new FileInfo(target).Length == bytes.Length && SHA256.HashData(File.ReadAllBytes(target)).AsSpan().SequenceEqual(hash))
                    {
                        relative = Folder + "/" + name;
                        return true;
                    }

                    continue;
                }

                if (!AtomicFile.TryWriteAllBytes(target, bytes, out error))
                {
                    return false;
                }

                relative = Folder + "/" + name;
                return true;
            }

            error = "too many files of that name in " + Folder;
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string SafeStem(string stem)
    {
        var chars = stem.Where(c => !Path.GetInvalidFileNameChars().Contains(c) && c is not ('/' or '\\' or ':')).ToArray();
        var text = new string(chars).Trim().TrimEnd('.');
        if (text.Length > 60)
        {
            text = text[..60].Trim();
        }

        return text.Length == 0 ? "file" : text;
    }

    private static string SafeExtension(string extension) =>
        extension.Length is > 1 and <= 10 && extension.Skip(1).All(c => c < 128 && char.IsLetterOrDigit(c)) ? extension.ToLowerInvariant() : string.Empty;
}
