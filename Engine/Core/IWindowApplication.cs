namespace Wisko.Engine.Core;

/// <summary>
/// What an <see cref="EngineWindow"/> drives: the editor (<see cref="EngineApplication"/>) or a standalone game
/// (<see cref="Runtime.GameApplication"/>). The window owns the loop, input events and presentation;
/// the application owns everything it shows.
/// </summary>
internal interface IWindowApplication
{
    /// <summary>The window and its GL context exist: create GPU resources and load what the first frame needs.</summary>
    void Initialize();

    void Update(float deltaTime);

    void Render();

    /// <summary>
    /// Whether the window takes Escape for itself (the editor: Escape closes a menu, stops Play, ...). A standalone game
    /// answers false: Escape then reaches the game as an ordinary key, and only closing the window quits.
    /// </summary>
    bool InterceptsEscape { get; }

    /// <summary>Escape was pressed (only asked when <see cref="InterceptsEscape"/>): true when consumed, false closes the window.</summary>
    bool TryConsumeEscape();

    bool ShouldBeginRightMouseLook(float mouseX, float mouseY);

    /// <summary>Window close gate: false vetoes the close.</summary>
    bool RequestClose();

    void Shutdown();
}
