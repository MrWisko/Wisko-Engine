using StbImageSharp;
using Wisko.Engine.Math;
using Wisko.Engine.Text;
using Wisko.Engine.UI;

namespace Wisko.Engine.Runtime;

/// <summary>
/// An exported game's own screens before and instead of the game: the splash picture, the loading
/// screen and the error screen. Neutral and plain: the game's name, never the editor's look or Wisko's branding.
/// </summary>
internal sealed class GameScreens : IDisposable
{
    private static readonly Vector3 Background = new(0.067f, 0.075f, 0.094f);
    private static readonly Vector3 Text = new(0.93f, 0.94f, 0.96f);
    private static readonly Vector3 Muted = new(0.62f, 0.65f, 0.71f);
    private static readonly Vector3 Track = new(0.18f, 0.20f, 0.24f);
    private static readonly Vector3 Bar = new(0.80f, 0.83f, 0.88f);
    private static readonly Vector3 ErrorAccent = new(0.90f, 0.36f, 0.32f);

    private readonly IUiBackend _ui;
    private readonly IUiRenderer _screen;
    private readonly IUiImageRenderer _images;
    private readonly GameManifest _manifest;
    private readonly GameLaunch _launch;
    private readonly bool _showLoading;
    private UiTexture? _splash;
    private readonly int _splashWidth;
    private readonly int _splashHeight;

    public GameScreens(IUiBackend ui, GameManifest manifest, GameLaunch launch)
    {
        _ui = ui;
        _manifest = manifest;
        _launch = launch;
        _showLoading = manifest.Startup.ShowLoadingScreen;
        _screen = ui.CreateRenderer();
        _images = ui.CreateImageRenderer();
        if (manifest.Startup.SplashImage is { } splash)
        {
            try
            {
                var decoded = ImageResult.FromMemory(File.ReadAllBytes(Path.Combine(launch.ContentFolder, splash)), ColorComponents.RedGreenBlueAlpha);
                _splash = ui.CreateTexture(decoded.Data, decoded.Width, decoded.Height);
                _splashWidth = decoded.Width;
                _splashHeight = decoded.Height;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Game] The splash picture could not be read: {ex.Message}");
            }
        }
    }

    public bool HasSplash => _splash is not null;

    /// <summary>The game is playing: the splash picture's texture is no longer needed.</summary>
    public void ReleaseSplash()
    {
        if (_splash is { } splash)
        {
            _ui.DestroyTexture(splash);
            _splash = null;
        }
    }

    public void DrawLoading(int width, int height, float dpiScale, double seconds)
    {
        _screen.BeginBatch(dpiScale);
        _screen.DrawRect(0f, 0f, width, height, _splash is null ? Background : Vector3.Zero);
        if (_splash is { } splash)
        {
            _screen.Flush(width, height);
            // The picture fits the window, centred, its proportions kept.
            var scale = MathF.Min(width / (float)_splashWidth, height / (float)_splashHeight);
            var w = _splashWidth * scale;
            var h = _splashHeight * scale;
            _images.Draw(splash, (width - w) * 0.5f, (height - h) * 0.5f, w, h, width, height);
            if (seconds < _manifest.Startup.SplashSeconds || !_showLoading)
            {
                return;
            }

            _screen.BeginBatch(dpiScale);
        }
        else if (!_showLoading)
        {
            _screen.Flush(width, height);
            return;
        }

        var name = UiText.Fit(_screen, _manifest.Name, width - 64f, 2.6f, FontWeight.SemiBold);
        var nameWidth = _screen.MeasureWidth(name, 2.6f, FontWeight.SemiBold);
        var centreY = height * 0.5f;
        if (_splash is null)
        {
            _screen.DrawString((width - nameWidth) * 0.5f, centreY - 56f, name, Text, 2.6f, FontWeight.SemiBold);
        }

        // An indeterminate bar: loading has no reliable percentage, so it only shows the game is working.
        const float barWidth = 240f;
        const float barHeight = 4f;
        var barX = (width - barWidth) * 0.5f;
        var barY = _splash is null ? centreY + 4f : height - 48f;
        _screen.DrawRect(barX, barY, barWidth, barHeight, Track);
        var phase = (float)(seconds * 0.6 % 1.0);
        var segment = barWidth * 0.3f;
        var start = barX - segment + (barWidth + segment) * phase;
        var left = MathF.Max(start, barX);
        var right = MathF.Min(start + segment, barX + barWidth);
        if (right > left)
        {
            _screen.DrawRect(left, barY, right - left, barHeight, Bar);
        }

        const string loading = "Loading";
        var loadingWidth = _screen.MeasureWidth(loading, 1.3f);
        _screen.DrawString((width - loadingWidth) * 0.5f, barY + 16f, loading, Muted, 1.3f);
        _screen.Flush(width, height);
    }

    public void DrawError(int width, int height, float dpiScale, string message)
    {
        _screen.BeginBatch(dpiScale);
        _screen.DrawRect(0f, 0f, width, height, Background);
        var left = MathF.Max(32f, width * 0.12f);
        var maxWidth = width - left * 2f;
        var y = height * 0.30f;
        _screen.DrawRect(left, y - 18f, 48f, 4f, ErrorAccent);
        _screen.DrawString(left, y, UiText.Fit(_screen, $"{_manifest.Name} stopped", maxWidth, 2.2f, FontWeight.SemiBold), Text, 2.2f, FontWeight.SemiBold);
        y += 56f;
        foreach (var line in Wrap(message, maxWidth, 1.35f).Take(8))
        {
            _screen.DrawString(left, y, line, Text, 1.35f);
            y += 26f;
        }

        y += 18f;
        if (_launch.LogPath is { } log)
        {
            _screen.DrawString(left, y, "The details are in the game's log:", Muted, 1.2f);
            y += 24f;
            _screen.DrawString(left, y, UiText.Fit(_screen, log, maxWidth, 1.2f), Muted, 1.2f);
            y += 36f;
        }

        _screen.DrawString(left, y, "Close this window to quit.", Muted, 1.2f);
        _screen.Flush(width, height);
    }

    public void Dispose()
    {
        ReleaseSplash();
        _images.Dispose();
        _screen.Dispose();
    }

    private IEnumerable<string> Wrap(string text, float maxWidth, float scale)
    {
        var line = string.Empty;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && _screen.MeasureWidth(candidate, scale) > maxWidth)
            {
                yield return line;
                line = word;
            }
            else
            {
                line = candidate;
            }
        }

        if (line.Length > 0)
        {
            yield return UiText.Fit(_screen, line, maxWidth, scale);
        }
    }
}
