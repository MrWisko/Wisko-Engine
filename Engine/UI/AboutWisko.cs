using System.Runtime.InteropServices;
using Wisko.Engine.Core;
using Wisko.Engine.Export;

namespace Wisko.Engine.UI;

/// <summary>
/// The About Wisko window (the Project Hub's About button, the editor's Project ▸ About Wisko…): the version, the build id
/// and the source commit it was built from, where this copy of Wisko runs from, and whether Export Game has what it
/// needs (the game runtime next to the editor, Inno Setup for installers). Shown with Wisko's own modal dialog.
/// </summary>
internal static class AboutWisko
{
    public const string Title = "About Wisko";

    /// <summary>The window: the lines below and a single Close button (Enter or Escape closes it too).</summary>
    public static ConfirmRequest Request() =>
        new(Title, Message(BuildIdentity.Current, ExportEnvironment.Current(), AppContext.BaseDirectory), ["Close"], _ => { }, Width: 560f);

    /// <summary>The window's text, one line per fact.</summary>
    public static string Message(BuildIdentity build, ExportEnvironment export, string appFolder)
    {
        var lines = new List<string>
        {
            $"Wisko Engine {build.Version} ({RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()})"
        };
        if (build.IsStamped)
        {
            lines.Add($"Build: {build.BuildId}");
            lines.Add($"Source commit: {build.ShortCommit}{(build.Branch is null ? string.Empty : $" ({build.Branch})")}");
            if (build.SourceModified == true)
            {
                lines.Add("The source had changes that were not committed.");
            }

            if (build.BuiltUtc is { } built)
            {
                lines.Add($"Built: {built:yyyy-MM-dd HH:mm} UTC");
            }
        }
        else
        {
            lines.Add("Build: local build (no build id or source commit)");
        }

        lines.Add($"Runs from: {ShortFolder(appFolder)}");
        var runtime = export.Template is { } template
            ? $"game runtime {template.EngineVersion}" + (template.EngineVersion == export.EditorVersion ? string.Empty : " (another version)")
            : "no game runtime";
        lines.Add($"Export Game: {runtime}; installers: {(export.InnoSetupCompiler is null ? "Inno Setup 6 not found" : "Inno Setup 6")}");
        lines.Add($".NET {Environment.Version}");
        return string.Join('\n', lines);
    }

    // %LOCALAPPDATA% and %USERPROFILE% stand for the person's own folders, so the path fits the window.
    private static string ShortFolder(string folder)
    {
        folder = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var (variable, special) in new[]
                 {
                     ("%LOCALAPPDATA%", Environment.SpecialFolder.LocalApplicationData),
                     ("%USERPROFILE%", Environment.SpecialFolder.UserProfile)
                 })
        {
            var root = Environment.GetFolderPath(special).TrimEnd(Path.DirectorySeparatorChar);
            if (root.Length > 0 && folder.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return variable + folder[root.Length..];
            }
        }

        return folder;
    }
}
