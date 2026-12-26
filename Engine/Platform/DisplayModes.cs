namespace Wisko.Engine.Platform;

/// <summary>One video mode of a monitor.</summary>
public readonly record struct DisplayMode(int Width, int Height, int RefreshRate)
{
    public string Name => FormattableString.Invariant($"{Width} × {Height}, {RefreshRate} Hz");
}

/// <summary>
/// The video modes of the monitor the editor window is on (exclusive fullscreen), filled by the window when it
/// opens and when it moves to another monitor. Empty before a window exists (tests, headless tools).
/// </summary>
public static class DisplayModes
{
    private static IReadOnlyList<DisplayMode> _modes = [];

    /// <summary>The monitor's modes, largest first, then fastest; duplicates removed.</summary>
    public static IReadOnlyList<DisplayMode> Available => _modes;

    /// <summary>The monitor's mode now (the desktop's), or null when unknown.</summary>
    public static DisplayMode? Current { get; private set; }

    public static void Set(IEnumerable<DisplayMode> modes, DisplayMode? current)
    {
        _modes = modes.Where(m => m.Width > 0 && m.Height > 0 && m.RefreshRate > 0).Distinct()
            .OrderByDescending(m => m.Width * m.Height).ThenByDescending(m => m.RefreshRate).ToList();
        Current = current;
    }

    /// <summary>The mode a saved choice (0 values: the current mode) stands for, if the monitor has it.</summary>
    public static DisplayMode? Resolve(int width, int height, int refresh)
    {
        if (width <= 0 || height <= 0)
        {
            return Current;
        }

        foreach (var m in _modes)
        {
            if (m.Width == width && m.Height == height && (refresh <= 0 || m.RefreshRate == refresh))
            {
                return m;
            }
        }

        return null;
    }
}
