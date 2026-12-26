using System.Globalization;
using System.Text.Json;
using Wisko.Engine.Platform;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>The Universal (Metal) start-up state the sentinel file records.</summary>
internal enum UniversalHealthState
{
    /// <summary>No record (never started on this machine, or cleared with Try Again).</summary>
    None,

    /// <summary>A start began and has not finished healthily (a crash during start-up leaves this behind).</summary>
    Starting,

    /// <summary>The last start finished: 120 healthy frames, or a clean shutdown after a successful start.</summary>
    Healthy
}

/// <summary>
/// The Universal renderer's crash-loop sentinel on the Mac (fallback design §3 L1): <c>universal-health.json</c> beside
/// the editor preferences. Before the Metal start-up it says <c>starting</c>; after 120 healthy frames (or a clean
/// shutdown after a successful start) <c>healthy</c>. A launch that finds <c>starting</c> left by an earlier process
/// knows that process died while starting the Universal renderer, and draws Classic this session with that reason.
/// A bgfx fatal error is recorded as <c>lastFatal</c> and leaves <c>starting</c>. Try Again clears it. Writes are
/// atomic; reading never throws (an unreadable file counts as no record).
/// </summary>
internal sealed class UniversalHealth(string path)
{
    public const string FileName = "universal-health.json";

    /// <summary>Healthy frames after which a start counts as healthy.</summary>
    public const int HealthyFrames = 120;

    public string Path { get; } = path;

    public (UniversalHealthState State, string? Build, string? Time, string? LastFatal) Read()
    {
        try
        {
            if (!File.Exists(Path))
            {
                return (UniversalHealthState.None, null, null, null);
            }

            using var document = JsonDocument.Parse(File.ReadAllBytes(Path));
            var root = document.RootElement;
            string? Text(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            var state = Text("State") switch
            {
                "starting" => UniversalHealthState.Starting,
                "healthy" => UniversalHealthState.Healthy,
                _ => UniversalHealthState.None
            };
            return (state, Text("Build"), Text("Time"), Text("LastFatal"));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return (UniversalHealthState.None, null, null, null);
        }
    }

    public bool MarkStarting(string build) => Write("starting", build, null);

    public bool MarkHealthy(string build) => Write("healthy", build, null);

    /// <summary>A bgfx fatal error during this session: kept with the start-up state left as it is (or starting).</summary>
    public bool RecordFatal(string build, string text) => Write("starting", build, text);

    /// <summary>Try Again: forget the failed start.</summary>
    public bool Clear()
    {
        try
        {
            File.Delete(Path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[Graphics] Could not clear {Path}: {ex.Message}");
            return false;
        }
    }

    private bool Write(string state, string build, string? lastFatal)
    {
        var directory = System.IO.Path.GetDirectoryName(Path);
        try
        {
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[Graphics] Could not write {Path}: {ex.Message}");
            return false;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("FormatVersion", 1);
            writer.WriteString("State", state);
            writer.WriteString("Build", build);
            writer.WriteString("Time", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            if (lastFatal is not null)
            {
                writer.WriteString("LastFatal", lastFatal);
            }

            writer.WriteEndObject();
        }

        if (!AtomicFile.TryWriteAllText(Path, System.Text.Encoding.UTF8.GetString(stream.ToArray()) + "\n", out var error))
        {
            Console.WriteLine($"[Graphics] Could not write {Path}: {error}");
            return false;
        }

        return true;
    }
}
