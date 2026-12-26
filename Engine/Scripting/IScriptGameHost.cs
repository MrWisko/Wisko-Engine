namespace Wisko.Engine.Scripting;

/// <summary>
/// What scripts' <c>Game</c> global talks to: the game's identity, its window and quitting. The editor's
/// Play and an exported game each provide one; a host without one (tests, tools) answers with an empty name, not
/// exported, windowed, and a <c>Game.Quit()</c> that only logs.
/// </summary>
public interface IScriptGameHost
{
    /// <summary>The game's name (the export's product name; in the editor, the project's name).</summary>
    string Name { get; }

    /// <summary>The game's version ("1.0.0"; in the editor, the version the export settings give, or "").</summary>
    string Version { get; }

    /// <summary>True in an exported game, false in the editor's Play.</summary>
    bool IsExported { get; }

    /// <summary>Whether the game fills the screen; setting it asks the window to change (it may take a frame).</summary>
    bool Fullscreen { get; set; }

    /// <summary>
    /// The game asks to end: an exported game closes its window after this frame; the editor leaves Play. Never ends
    /// the frame that asked.
    /// </summary>
    void RequestQuit();
}
