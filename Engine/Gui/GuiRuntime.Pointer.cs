namespace Wisko.Engine.Gui;

/// <summary>What happened to an element beyond clicks and hovers, for scripts.</summary>
public enum GuiElementEventKind
{
    /// <summary>The player changed a Slider's Value, a Toggle's Checked or a Dropdown's SelectedIndex.</summary>
    ValueChanged,

    /// <summary>A Draggable element started moving with the pointer (it moved past a few pixels while held).</summary>
    DragStart,

    /// <summary>A dragged element moved (Delta: how far this frame).</summary>
    Drag,

    /// <summary>The drag ended (the button was released, or the element was let go).</summary>
    DragEnd,

    /// <summary>The wheel turned over the element (Delta.Y: notches, up positive).</summary>
    Scroll,

    /// <summary>Keyboard / controller navigation moved to the element.</summary>
    SelectionGained,

    /// <summary>Keyboard / controller navigation left the element.</summary>
    SelectionLost
}

/// <summary>One element event: what, which element, the pointer (canvas pixels) and a movement or wheel amount.</summary>
public readonly record struct GuiElementEvent(GuiElementEventKind Kind, int Id, float X = 0f, float Y = 0f, float DeltaX = 0f, float DeltaY = 0f);

/// <summary>This frame's keyboard / controller navigation (edges only).</summary>
[Flags]
public enum GuiNavigation
{
    None = 0,
    Next = 1,
    Previous = 2,
    Up = 4,
    Down = 8,
    Left = 16,
    Right = 32,
    Activate = 64,
    Back = 128
}

/// <summary>
/// The game GUI's pointer and navigation: every element that takes the pointer can be
/// hovered, pressed and clicked; Sliders, Toggles, Dropdowns, ScrollFrames and Draggable elements react on their own;
/// a Modal element keeps the pointer to itself; tooltips show after a short rest; keyboard / controller navigation is
/// opt-in. The original rules for Buttons and TextBoxes are unchanged.
/// <para>
/// Takes the pointer: Buttons, TextBoxes, ScrollFrames, Toggles, Sliders, Dropdowns (by type), and any element that is
/// Active or Draggable (an OnClick on a Frame makes it Active). The topmost one whose rectangle, cut to its clip,
/// contains the pointer is hit; it blocks everything below it, the 3D view included (<see cref="PointerBlocked"/>: the
/// game gets no mouse buttons or wheel this frame). It is clickable when it is enabled (a disabled control only blocks)
/// and it is not a TextBox or a plain ScrollFrame (those react themselves).
/// </para>
/// </summary>
public sealed partial class GuiRuntime
{
    /// <summary>Pixels a ScrollFrame moves per wheel notch.</summary>
    public const float WheelStep = 48f;

    /// <summary>How long the pointer rests on an element before its Tooltip shows.</summary>
    public const long TooltipDelayMilliseconds = 500;

    /// <summary>How far a Draggable element must be moved, held, before it follows the pointer (a shorter press is a click).</summary>
    public const float DragThreshold = 4f;

    private int? _sliderId;
    private int? _dragId;
    private bool _dragging;
    private float _dragLastX;
    private float _dragLastY;
    private float _dragStartX;
    private float _dragStartY;
    private (int Id, bool Vertical, float Grab)? _thumbDrag;
    private int? _listPressRow;
    private int? _tooltipCandidate;
    private long _tooltipSince;
    private bool _navigationEnabled;

    /// <summary>Slider, Toggle and Dropdown changes by the player, drags, wheel turns and navigation (for scripts).</summary>
    public event Action<GuiElementEvent>? ElementEvent;

    /// <summary>The time in milliseconds (tests replace it).</summary>
    public Func<long> Clock { get; set; } = static () => Environment.TickCount64;

    /// <summary>The topmost element that takes the pointer under it (null when none), enabled or not.</summary>
    public int? PointerElementId { get; private set; }

    /// <summary>The pointer is on the GUI this frame (over an element that takes it, held by one, or anywhere while a Modal shows): the game gets no mouse buttons or wheel.</summary>
    public bool PointerBlocked { get; private set; }

    /// <summary>The Dropdown whose list is open (null when none).</summary>
    public int? OpenDropdownId { get; private set; }

    /// <summary>The first option row the open list shows (0-based).</summary>
    public int DropdownFirstRow { get; private set; }

    /// <summary>The option row under the pointer or chosen by navigation (0-based; -1 when none).</summary>
    public int DropdownHoverRow { get; private set; } = -1;

    /// <summary>The element whose Tooltip shows (null when none), and where the pointer was when it appeared.</summary>
    public int? TooltipId { get; private set; }

    public float TooltipX { get; private set; }

    public float TooltipY { get; private set; }

    /// <summary>Keyboard and controller navigation (Tab / arrows / Enter / Escape, the D-pad, A and B): off until a script turns it on.</summary>
    public bool NavigationEnabled
    {
        get => _navigationEnabled;
        set
        {
            _navigationEnabled = value;
            if (!value)
            {
                SetNavigationFocus(null);
            }
        }
    }

    /// <summary>The element navigation is on (null when none).</summary>
    public int? NavigationFocusId { get; private set; }

    /// <summary>A number that changes whenever any element's runtime look changes (hover, press, focus, the open list, the tooltip).</summary>
    public int VisualVersion => HashCode.Combine(HoveredButtonId, CapturedButtonId, CapturedUnderPointer, OpenDropdownId, DropdownFirstRow, DropdownHoverRow,
        NavigationFocusId, HashCode.Combine(TooltipId, TooltipX, TooltipY, FocusedTextBoxId, CaretIndex, CaretVisible, _sliderId));

    /// <summary>How an element looks now because of the pointer and navigation.</summary>
    public GuiVisualState VisualStateOf(GuiElement element)
    {
        var id = element.Id;
        var state = GuiVisualState.None;
        if (id == CapturedButtonId && CapturedUnderPointer || id == _sliderId)
        {
            state |= GuiVisualState.Pressed;
        }
        else if (id == HoveredButtonId)
        {
            state |= GuiVisualState.Hovered;
        }

        if (id == NavigationFocusId)
        {
            state |= GuiVisualState.NavigationFocus;
        }

        if (id == OpenDropdownId)
        {
            state |= GuiVisualState.Open;
        }

        return state;
    }

    /// <summary>Everything about the element's runtime look in one number (a focused TextBox's caret included).</summary>
    public int VisualKeyOf(GuiElement element) =>
        element.Id == FocusedTextBoxId ? HashCode.Combine((int)VisualStateOf(element), CaretIndex, CaretVisible) : (int)VisualStateOf(element);

    /// <summary>
    /// One frame of pointer input. <paramref name="pointerInView"/> is false when the pointer is not over the game view
    /// (outside it, or over editor chrome): then nothing is hit. Returns true when this frame's left press was taken by
    /// the GUI (the caller must not use that press for anything else).
    /// </summary>
    public bool UpdatePointer(GuiRect canvas, float x, float y, bool pointerInView, bool leftPressed, bool leftHeld, bool leftReleased) =>
        UpdatePointer(canvas, x, y, pointerInView, leftPressed, leftHeld, leftReleased, 0f);

    /// <summary>As the other overload, with the wheel's notches this frame (up positive).</summary>
    public bool UpdatePointer(GuiRect canvas, float x, float y, bool pointerInView, bool leftPressed, bool leftHeld, bool leftReleased, float wheel)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        var entries = Update(canvas);
        pointerInView = pointerInView && canvas.Contains(x, y);
        PointerBlocked = false;

        // An open Dropdown's list is above everything: it takes the pointer first.
        if (OpenDropdownId is { } openId && OpenList(entries, canvas, openId, x, y, pointerInView, leftPressed, leftReleased, ref wheel) is { } listResult)
        {
            UpdateTooltip(entries, x, y, false, true);
            return listResult;
        }

        var modal = TopModal(entries);
        var top = pointerInView ? TopTaker(entries, x, y, modal) : null;
        PointerElementId = top?.Id;
        var hit = top is not null && IsClickable(top) ? top.Id : (int?)null;
        SetPointerOver(hit);

        // A TextBox: a press on it gives it the keyboard; a press anywhere else (or outside the game) lets go of it.
        if (FocusedTextBoxId is { } focused && (!EffectivelyVisible(focused) || leftPressed && top?.Id != focused))
        {
            ReleaseFocus(submitted: false);
        }

        if (leftPressed && top is GuiTextBox box)
        {
            Focus(box.Id, byScript: false);
        }

        // A held element that is no longer clickable is let go: no click.
        if (CapturedButtonId is { } held && !IsClickable(entries, held))
        {
            CapturedButtonId = null;
            ButtonEvent?.Invoke(GuiButtonEvent.Released, held);
        }

        // A press on anything that takes the pointer is used up (a disabled control just blocks), and so is any press
        // while a Modal shows; only a clickable element is captured.
        var consumed = leftPressed && (top is not null || modal is not null && pointerInView);
        if (leftPressed && top is not null && ThumbAt(top, x, y) is { } thumb)
        {
            _thumbDrag = thumb;
        }
        else if (leftPressed && hit is { } pressed)
        {
            if (CapturedButtonId is { } previous && previous != pressed)
            {
                ButtonEvent?.Invoke(GuiButtonEvent.Released, previous);
            }

            CapturedButtonId = pressed;
            ButtonEvent?.Invoke(GuiButtonEvent.Pressed, pressed);
            if (top is GuiSlider)
            {
                _sliderId = pressed;
            }

            if (top!.Draggable)
            {
                _dragId = pressed;
                _dragging = false;
                _dragStartX = _dragLastX = x;
                _dragStartY = _dragLastY = y;
            }
        }

        if (leftHeld)
        {
            Hold(x, y);
        }

        if (CapturedButtonId is { } captured && (leftReleased || !leftHeld))
        {
            CapturedButtonId = null;
            ButtonEvent?.Invoke(GuiButtonEvent.Released, captured);
            if (leftReleased && hit == captured && !_dragging)
            {
                Activate(captured, entries, canvas);
                ButtonClicked?.Invoke(captured);
            }
        }

        if (leftReleased || !leftHeld)
        {
            EndHolds(x, y);
        }

        if (wheel != 0f && top is not null)
        {
            Wheel(top, wheel, x, y);
        }

        CapturedUnderPointer = CapturedButtonId is { } stillHeld && hit == stillHeld;
        HoveredButtonId = CapturedButtonId is null && !leftHeld ? hit : null;
        PointerBlocked = top is not null || modal is not null && pointerInView || CapturedButtonId is not null || _sliderId is not null
            || _dragId is not null || _thumbDrag is not null;
        UpdateTooltip(entries, x, y, pointerInView && modal is null || pointerInView && top is not null, leftPressed || leftHeld);
        return consumed;
    }

    /// <summary>
    /// The pointer left the game (a script tab covers it, Play is stopping): no hover, no capture, no click, no drag, no
    /// open list or tooltip, and no TextBox keeps the keyboard.
    /// </summary>
    public void CancelPointer()
    {
        ReleaseFocus(submitted: false);
        SetPointerOver(null);
        if (CapturedButtonId is { } held)
        {
            CapturedButtonId = null;
            ButtonEvent?.Invoke(GuiButtonEvent.Released, held);
        }

        EndHolds(_dragLastX, _dragLastY);
        CloseDropdown();
        HoveredButtonId = null;
        CapturedUnderPointer = false;
        PointerElementId = null;
        PointerBlocked = false;
        TooltipId = null;
        _tooltipCandidate = null;
    }

    /// <summary>
    /// A script changed the GUI: a hovered or held element that can no longer be clicked (hidden, disabled, no area, gone)
    /// is let go now, by the same rule the next <see cref="UpdatePointer(GuiRect, float, float, bool, bool, bool, bool)"/>
    /// would apply, so no click can follow; an open list whose Dropdown went closes.
    /// </summary>
    public void ReleaseUnclickable()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (FocusedTextBoxId is { } focused && !EffectivelyVisible(focused))
        {
            ReleaseFocus(submitted: false);
        }

        var canvas = Layout.Canvas;
        var entries = Layout.Update(Document, canvas);
        if (OpenDropdownId is { } open && !IsClickable(entries, open))
        {
            CloseDropdown();
        }

        if (NavigationFocusId is { } selected && !IsNavigable(entries, selected))
        {
            SetNavigationFocus(null);
        }

        if (_sliderId is { } slider && !IsClickable(entries, slider))
        {
            _sliderId = null;
        }

        if (CapturedButtonId is null && HoveredButtonId is null && PointerOverButtonId is null)
        {
            return;
        }

        if (PointerOverButtonId is { } over && !IsClickable(entries, over))
        {
            SetPointerOver(null);
        }

        if (CapturedButtonId is { } held && !IsClickable(entries, held))
        {
            CapturedButtonId = null;
            CapturedUnderPointer = false;
            ButtonEvent?.Invoke(GuiButtonEvent.Released, held);
            EndHolds(_dragLastX, _dragLastY);
        }

        if (HoveredButtonId is { } hovered && !IsClickable(entries, hovered))
        {
            HoveredButtonId = null;
        }
    }

    /// <summary>
    /// One frame of keyboard / controller navigation (only while <see cref="NavigationEnabled"/>, and not while a
    /// TextBox has the keyboard). True when the GUI used it (the caller keeps those keys from the game).
    /// </summary>
    public bool HandleNavigation(GuiNavigation input)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (!_navigationEnabled || input == GuiNavigation.None || FocusedTextBoxId is not null)
        {
            return false;
        }

        var canvas = Layout.Canvas;
        var entries = Layout.Update(Document, canvas);

        // An open list: Up / Down choose, Activate takes the option, Back closes it.
        if (OpenDropdownId is { } open && Document.Find(open) is GuiDropdown dropdown)
        {
            if ((input & (GuiNavigation.Up | GuiNavigation.Previous)) != 0)
            {
                DropdownHoverRow = global::System.Math.Max(0, DropdownHoverRow - 1);
            }
            else if ((input & (GuiNavigation.Down | GuiNavigation.Next)) != 0)
            {
                DropdownHoverRow = global::System.Math.Min(dropdown.Options.Count - 1, DropdownHoverRow + 1);
            }

            KeepRowVisible(dropdown, canvas);
            if ((input & GuiNavigation.Activate) != 0 && DropdownHoverRow >= 0)
            {
                Select(dropdown, DropdownHoverRow + 1);
                CloseDropdown();
            }
            else if ((input & GuiNavigation.Back) != 0)
            {
                CloseDropdown();
            }

            return true;
        }

        var candidates = Navigable(entries);
        if (candidates.Count == 0)
        {
            SetNavigationFocus(null);
            return false;
        }

        var index = NavigationFocusId is { } current ? candidates.FindIndex(element => element.Id == current) : -1;
        if (index < 0)
        {
            if ((input & GuiNavigation.Back) != 0)
            {
                return false;
            }

            SetNavigationFocus(candidates[0].Id);
            return true;
        }

        var focusedElement = candidates[index];
        if (focusedElement is GuiSlider { Enabled: true } slider && (input & (GuiNavigation.Left | GuiNavigation.Right)) != 0)
        {
            var step = slider.Step > 0d ? slider.Step : (slider.MaxValue - slider.MinValue) / 20d;
            SetSlider(slider, slider.Value + ((input & GuiNavigation.Right) != 0 ? step : -step));
            return true;
        }

        if ((input & (GuiNavigation.Next | GuiNavigation.Down | GuiNavigation.Right)) != 0)
        {
            SetNavigationFocus(candidates[(index + 1) % candidates.Count].Id);
        }
        else if ((input & (GuiNavigation.Previous | GuiNavigation.Up | GuiNavigation.Left)) != 0)
        {
            SetNavigationFocus(candidates[(index - 1 + candidates.Count) % candidates.Count].Id);
        }
        else if ((input & GuiNavigation.Activate) != 0)
        {
            if (focusedElement is GuiTextBox)
            {
                Focus(focusedElement.Id, byScript: false);
            }
            else if (IsClickable(focusedElement))
            {
                ButtonEvent?.Invoke(GuiButtonEvent.Pressed, focusedElement.Id);
                ButtonEvent?.Invoke(GuiButtonEvent.Released, focusedElement.Id);
                Activate(focusedElement.Id, entries, canvas);
                ButtonClicked?.Invoke(focusedElement.Id);
            }
        }
        else if ((input & GuiNavigation.Back) != 0)
        {
            SetNavigationFocus(null);
        }

        return true;
    }

    /// <summary>Moves navigation to an element (null: none); false when it cannot be navigated to.</summary>
    public bool SelectElement(int? id)
    {
        if (id is null)
        {
            SetNavigationFocus(null);
            return true;
        }

        var entries = Layout.Update(Document, Layout.Canvas);
        if (!IsNavigable(entries, id.Value))
        {
            return false;
        }

        SetNavigationFocus(id);
        return true;
    }

    // ---- Pointer helpers ----

    // The open list: hover, wheel, choosing an option, closing on a press outside. Null: the pointer is not the list's
    // this frame (carry on as usual); else whether the press was used.
    private bool? OpenList(IReadOnlyList<GuiLayoutEntry> entries, GuiRect canvas, int openId, float x, float y, bool inView, bool pressed, bool released, ref float wheel)
    {
        if (!IsClickable(entries, openId) || Document.Find(openId) is not GuiDropdown dropdown || !Layout.TryGet(openId, out var entry))
        {
            CloseDropdown();
            return null;
        }

        var (list, row, visible) = GuiWidgetGeometry.DropdownList(entry.Rect, dropdown.Options.Count, dropdown.MaxVisibleOptions, canvas);
        DropdownFirstRow = global::System.Math.Clamp(DropdownFirstRow, 0, global::System.Math.Max(0, dropdown.Options.Count - visible));
        var inList = inView && list.Contains(x, y);
        SetPointerOver(null);
        HoveredButtonId = null;
        PointerBlocked = inView;
        PointerElementId = inView ? openId : null;
        if (inList)
        {
            DropdownHoverRow = global::System.Math.Clamp(DropdownFirstRow + (int)((y - list.Y) / row), 0, dropdown.Options.Count - 1);
            if (wheel != 0f)
            {
                DropdownFirstRow = global::System.Math.Clamp(DropdownFirstRow - global::System.Math.Sign(wheel) * global::System.Math.Max(1, (int)MathF.Round(MathF.Abs(wheel))),
                    0, global::System.Math.Max(0, dropdown.Options.Count - visible));
                wheel = 0f;
            }

            if (pressed)
            {
                _listPressRow = DropdownHoverRow;
            }

            if (released && _listPressRow is { } chosen && chosen == DropdownHoverRow)
            {
                Select(dropdown, chosen + 1);
                CloseDropdown();
            }

            if (released)
            {
                _listPressRow = null;
            }

            return pressed;
        }

        if (pressed)
        {
            CloseDropdown(); // a press outside the list (on its Dropdown too) only closes it
            return true;
        }

        return inView;
    }

    private void CloseDropdown()
    {
        OpenDropdownId = null;
        DropdownHoverRow = -1;
        DropdownFirstRow = 0;
        _listPressRow = null;
    }

    // A click (or navigation's Activate) on an element: what its type does on its own.
    private void Activate(int id, IReadOnlyList<GuiLayoutEntry> entries, GuiRect canvas)
    {
        switch (Document.Find(id))
        {
            case GuiToggle toggle when toggle.Enabled:
                if (toggle.Style == GuiToggleStyle.Radio)
                {
                    if (!toggle.Checked)
                    {
                        toggle.Checked = true;
                        Changed(toggle.Id);
                        UncheckGroup(toggle);
                    }
                }
                else
                {
                    toggle.Checked = !toggle.Checked;
                    Changed(toggle.Id);
                }

                break;
            case GuiDropdown dropdown when dropdown.Enabled && dropdown.Options.Count > 0:
                OpenDropdownId = id;
                DropdownHoverRow = dropdown.SelectedIndex - 1;
                DropdownFirstRow = 0;
                KeepRowVisible(dropdown, canvas);
                TooltipId = null;
                break;
        }
    }

    // Radio buttons with the same Group and parent: only one is checked.
    private void UncheckGroup(GuiToggle toggle)
    {
        if (toggle.Parent is not { } parent)
        {
            return;
        }

        foreach (var sibling in parent.Children)
        {
            if (sibling is GuiToggle { Style: GuiToggleStyle.Radio, Checked: true } other && !ReferenceEquals(other, toggle) && other.Group == toggle.Group)
            {
                other.Checked = false;
                Changed(other.Id);
            }
        }
    }

    private void Select(GuiDropdown dropdown, int index)
    {
        if (dropdown.SelectedIndex != index)
        {
            dropdown.SelectedIndex = index;
            Changed(dropdown.Id);
        }
    }

    private void KeepRowVisible(GuiDropdown dropdown, GuiRect canvas)
    {
        if (!Layout.TryGet(dropdown.Id, out var entry))
        {
            return;
        }

        var (_, _, visible) = GuiWidgetGeometry.DropdownList(entry.Rect, dropdown.Options.Count, dropdown.MaxVisibleOptions, canvas);
        if (DropdownHoverRow >= 0 && visible > 0)
        {
            if (DropdownHoverRow < DropdownFirstRow)
            {
                DropdownFirstRow = DropdownHoverRow;
            }
            else if (DropdownHoverRow >= DropdownFirstRow + visible)
            {
                DropdownFirstRow = DropdownHoverRow - visible + 1;
            }
        }
    }

    private void Changed(int id) => ElementEvent?.Invoke(new GuiElementEvent(GuiElementEventKind.ValueChanged, id));

    // While the left button is held: a Slider follows the pointer, a Draggable element moves, a scroll bar thumb scrolls.
    private void Hold(float x, float y)
    {
        if (_sliderId is { } sliderId && Document.Find(sliderId) is GuiSlider { Enabled: true } slider && Layout.TryGet(sliderId, out var sliderEntry))
        {
            SetSlider(slider, slider.ValueAt(GuiWidgetGeometry.SliderFractionAt(slider, sliderEntry.Rect, 1f, x, y)));
        }

        if (_dragId is { } dragId && Document.Find(dragId) is { } dragged)
        {
            if (!_dragging && MathF.Abs(x - _dragStartX) + MathF.Abs(y - _dragStartY) >= DragThreshold)
            {
                _dragging = true;
                ElementEvent?.Invoke(new GuiElementEvent(GuiElementEventKind.DragStart, dragId, x, y));
            }

            if (_dragging && (x != _dragLastX || y != _dragLastY))
            {
                var dx = x - _dragLastX;
                var dy = y - _dragLastY;
                var position = dragged.Position;
                dragged.Position = new GuiDim2(position.X.Scale, position.X.Offset + dx, position.Y.Scale, position.Y.Offset + dy);
                ElementEvent?.Invoke(new GuiElementEvent(GuiElementEventKind.Drag, dragId, x, y, dx, dy));
            }

            // Only while dragging: the first move past the threshold carries everything since the press, so the element
            // keeps the exact offset at which it was grabbed.
            if (_dragging)
            {
                _dragLastX = x;
                _dragLastY = y;
            }
        }

        if (_thumbDrag is { } thumb && Document.Find(thumb.Id) is GuiScrollFrame frame && Layout.TryGetScroll(thumb.Id, out var info)
            && Layout.TryGet(thumb.Id, out var frameEntry))
        {
            var (vertical, horizontal) = GuiWidgetGeometry.ScrollThumbs(frame, frameEntry.Rect, info, 1f);
            var position = frame.CanvasPosition;
            if (thumb.Vertical && vertical is { } v)
            {
                var track = frameEntry.Rect.Height - (horizontal is null ? 0f : frame.ScrollBarThickness) - v.Height;
                var top = y - thumb.Grab - frameEntry.Rect.Y;
                frame.CanvasPosition = position with { Y = track > 0f ? global::System.Math.Clamp(top / track, 0f, 1f) * info.MaxScrollY : 0f };
            }
            else if (!thumb.Vertical && horizontal is { } h)
            {
                var track = frameEntry.Rect.Width - (vertical is null ? 0f : frame.ScrollBarThickness) - h.Width;
                var left = x - thumb.Grab - frameEntry.Rect.X;
                frame.CanvasPosition = position with { X = track > 0f ? global::System.Math.Clamp(left / track, 0f, 1f) * info.MaxScrollX : 0f };
            }
        }
    }

    private void EndHolds(float x, float y)
    {
        _sliderId = null;
        _thumbDrag = null;
        if (_dragId is { } dragId)
        {
            if (_dragging)
            {
                ElementEvent?.Invoke(new GuiElementEvent(GuiElementEventKind.DragEnd, dragId, x, y));
            }

            _dragId = null;
            _dragging = false;
        }
    }

    private void SetSlider(GuiSlider slider, double value)
    {
        var before = slider.Value;
        slider.Value = value;
        if (slider.Value != before)
        {
            Changed(slider.Id);
        }
    }

    // The wheel over an element: the nearest ScrollFrame (it or above it) that can scroll that way moves, and the
    // element is told (OnScroll).
    private void Wheel(GuiElement top, float wheel, float x, float y)
    {
        ElementEvent?.Invoke(new GuiElementEvent(GuiElementEventKind.Scroll, top.Id, x, y, 0f, wheel));
        for (GuiNode? node = top; node is GuiElement element; node = element.Parent)
        {
            if (element is not GuiScrollFrame { ScrollingEnabled: true } frame || !Layout.TryGetScroll(frame.Id, out var info))
            {
                continue;
            }

            var position = frame.CanvasPosition;
            if (frame.ScrollingDirection != GuiScrollDirection.Horizontal && info.MaxScrollY > 0f)
            {
                var next = global::System.Math.Clamp(info.ScrollY - wheel * WheelStep, 0f, info.MaxScrollY);
                if (next != info.ScrollY)
                {
                    frame.CanvasPosition = position with { Y = next };
                    return;
                }
            }
            else if (frame.ScrollingDirection != GuiScrollDirection.Vertical && info.MaxScrollX > 0f)
            {
                var next = global::System.Math.Clamp(info.ScrollX - wheel * WheelStep, 0f, info.MaxScrollX);
                if (next != info.ScrollX)
                {
                    frame.CanvasPosition = position with { X = next };
                    return;
                }
            }
        }
    }

    // A ScrollFrame's scroll bar thumb under the pointer (the hit element or one above it), with where on it the pointer grabbed.
    private (int Id, bool Vertical, float Grab)? ThumbAt(GuiElement top, float x, float y)
    {
        for (GuiNode? node = top; node is GuiElement element; node = element.Parent)
        {
            if (element is GuiScrollFrame { ScrollingEnabled: true } frame && Layout.TryGetScroll(frame.Id, out var info) && Layout.TryGet(frame.Id, out var entry))
            {
                var (vertical, horizontal) = GuiWidgetGeometry.ScrollThumbs(frame, entry.Rect, info, 1f);
                if (vertical is { } v && x >= v.X && x <= v.Right && y >= entry.Rect.Y && y <= entry.Rect.Bottom)
                {
                    return (frame.Id, true, v.Contains(x, y) ? y - v.Y : v.Height * 0.5f);
                }

                if (horizontal is { } h && y >= h.Y && y <= h.Bottom && x >= entry.Rect.X && x <= entry.Rect.Right)
                {
                    return (frame.Id, false, h.Contains(x, y) ? x - h.X : h.Width * 0.5f);
                }
            }
        }

        return null;
    }

    // The Tooltip under a resting pointer (the topmost visible element there, or the nearest one above it that has one).
    private void UpdateTooltip(IReadOnlyList<GuiLayoutEntry> entries, float x, float y, bool inView, bool pressing)
    {
        var now = Clock();
        int? owner = null;
        if (inView)
        {
            for (var i = entries.Count - 1; i >= 0 && owner is null; i--)
            {
                var entry = entries[i];
                if (!entry.Visible || !entry.Rect.Contains(x, y) || !entry.Clip.Contains(x, y))
                {
                    continue;
                }

                for (GuiNode? node = entry.Element; node is GuiElement element; node = element.Parent)
                {
                    if (element.Tooltip.Length > 0)
                    {
                        owner = element.Id;
                        break;
                    }
                }

                break;
            }
        }

        if (owner != _tooltipCandidate || pressing)
        {
            _tooltipCandidate = owner;
            _tooltipSince = now;
            TooltipId = null;
            return;
        }

        if (owner is { } shown && TooltipId != shown && now - _tooltipSince >= TooltipDelayMilliseconds)
        {
            TooltipId = shown;
            TooltipX = x;
            TooltipY = y;
        }
    }

    // ---- Who takes the pointer ----

    // The topmost visible Modal element (null when none): only it and what is inside it get the pointer.
    private static GuiElement? TopModal(IReadOnlyList<GuiLayoutEntry> entries)
    {
        for (var i = entries.Count - 1; i >= 0; i--)
        {
            if (entries[i].Element.Modal && entries[i].Visible)
            {
                return entries[i].Element;
            }
        }

        return null;
    }

    // The topmost element that takes the pointer under the point (inside the modal, when there is one).
    private static GuiElement? TopTaker(IReadOnlyList<GuiLayoutEntry> entries, float x, float y, GuiElement? modal)
    {
        for (var i = entries.Count - 1; i >= 0; i--)
        {
            var entry = entries[i];
            if (Occupies(entry) && entry.Rect.Contains(x, y) && entry.Clip.Contains(x, y) && (modal is null || IsInside(entry.Element, modal)))
            {
                return entry.Element;
            }
        }

        return null;
    }

    private static bool IsInside(GuiElement element, GuiElement ancestor)
    {
        for (GuiNode? node = element; node is GuiElement current; node = current.Parent)
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    // A visible element that takes the pointer, with some area inside its clip.
    private static bool Occupies(GuiLayoutEntry entry) =>
        entry.Element.TakesPointer && entry.Visible && entry.Rect.Width > 0f && entry.Rect.Height > 0f && entry.Rect.Overlaps(entry.Clip);

    // Hover, press, release and click go to enabled controls and Active / Draggable elements (not TextBoxes, not a plain ScrollFrame).
    private static bool IsClickable(GuiElement element) => element switch
    {
        GuiButton button => button.Enabled,
        GuiToggle toggle => toggle.Enabled,
        GuiSlider slider => slider.Enabled,
        GuiDropdown dropdown => dropdown.Enabled,
        GuiTextBox => false,
        _ => element.Active || element.Draggable
    };

    private bool IsClickable(IReadOnlyList<GuiLayoutEntry> entries, int id) =>
        Layout.TryGet(id, out var entry) && Occupies(entry) && IsClickable(entry.Element) && (TopModal(entries) is not { } modal || IsInside(entry.Element, modal));

    // ---- Navigation ----

    private List<GuiElement> Navigable(IReadOnlyList<GuiLayoutEntry> entries)
    {
        var modal = TopModal(entries);
        var laidOut = !Layout.Canvas.IsEmpty;
        var result = new List<GuiElement>();
        foreach (var entry in entries)
        {
            // Before the first layout (a script's Start) there is no canvas yet: what is shown counts, wherever it is.
            if ((laidOut ? Occupies(entry) : entry.Element.TakesPointer && entry.Visible)
                && (entry.Element.InteractiveByType || entry.Element.Selectable || entry.Element.Active)
                && (IsClickable(entry.Element) || entry.Element is GuiTextBox) && (modal is null || IsInside(entry.Element, modal)))
            {
                result.Add(entry.Element);
            }
        }

        return result;
    }

    private bool IsNavigable(IReadOnlyList<GuiLayoutEntry> entries, int id)
    {
        foreach (var element in Navigable(entries))
        {
            if (element.Id == id)
            {
                return true;
            }
        }

        return false;
    }

    private void SetNavigationFocus(int? id)
    {
        if (NavigationFocusId == id)
        {
            return;
        }

        if (NavigationFocusId is { } left)
        {
            ElementEvent?.Invoke(new GuiElementEvent(GuiElementEventKind.SelectionLost, left));
        }

        NavigationFocusId = id;
        if (id is { } gained)
        {
            ElementEvent?.Invoke(new GuiElementEvent(GuiElementEventKind.SelectionGained, gained));
        }
    }
}
