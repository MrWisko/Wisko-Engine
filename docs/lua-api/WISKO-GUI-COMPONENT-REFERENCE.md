# Wisko GUI component reference

Generated from the engine (`Engine/Gui/GuiComponentDocs.cs`, `Wisko.Tests --generate-lua-api-docs docs`); a check fails when it is out of date. Scripts create elements with `UI.Create(type, options)` and change any property below afterwards; the editor's Properties panel shows the same properties. Values: colours are `#RRGGBB`/`#RRGGBBAA` or `Color.new(r, g, b, a)`; vectors are `Vector2.new(x, y)`; dimensions are `Dim2.new(xScale, xOffset, yScale, yOffset)` or `{ xScale, xOffset, yScale, yOffset }`. See the [Lua API reference](WISKO-LUA-API-REFERENCE.md) for the functions.

## Contents

- [Frame](#frame)
- [Text](#text)
- [Button](#button)
- [Image](#image)
- [TextBox](#textbox)
- [ScrollFrame](#scrollframe)
- [Toggle](#toggle)
- [Slider](#slider)
- [ProgressBar](#progressbar)
- [Dropdown](#dropdown)
- [Every element](#every-element)
- [Events](#events)

## Frame

A rectangle: panels, backgrounds, bars, containers. Arranges its children with Layout (lists, grids) and can be Modal.

32 properties besides the ones [every element](#every-element) has.

### Frame: Appearance

| Property | Type | Default | Notes |
|---|---|---|---|
| `Alpha` | number | 1 | How opaque the element and everything inside it are: 0 invisible (still there) to 1 (fades whole menus). Tweenable. From 0 to 1. |
| `BorderColor` | Color | #FFFFFF | The outline's colour. Tweenable. |
| `BorderSize` | number | 0 | The outline's width in pixels (0: none), drawn inside the element's box. Tweenable. From 0 to 1000. |
| `CornerRadius` | number | 0 | Rounded corners: the radius in pixels (0: square). Tweenable. From 0 to 10000. |
| `GradientColor` | Color | #FFFFFF | The colour the background fades to. Tweenable. |
| `GradientEnabled` | boolean | false | Whether the background fades from its colour to GradientColor. |
| `GradientRotation` | number | 90 | The fade's direction in degrees: 0 left to right, 90 top to bottom. Tweenable. |
| `ShadowColor` | Color | #00000078 | The shadow's colour and strength (its alpha). Tweenable. |
| `ShadowOffset` | Vector2 | 0, 4 | How far the shadow is moved, in pixels (down is positive). Tweenable. |
| `ShadowSize` | number | 0 | A soft shadow behind the element: its blur in pixels (0: none). Tweenable. From 0 to 500. |

### Frame: Behaviour

| Property | Type | Default | Notes |
|---|---|---|---|
| `Active` | boolean | false | Whether the element takes the pointer: it gets OnClick and the other pointer events and blocks the game under it (Buttons, TextBoxes and the new controls always do). |
| `ClipsChildren` | boolean | false | Whether children are cut to this element's box (a ScrollFrame always cuts). |
| `Draggable` | boolean | false | Whether the player can drag the element with the left button (it moves; OnDragStart, OnDrag and OnDragEnd follow). |
| `Modal` | boolean | false | While visible, only this element and its descendants get the pointer and keyboard focus (a dialog); the game is blocked. |
| `Selectable` | boolean | false | Whether keyboard and controller navigation (UI.SetNavigationEnabled) also stops at this element when it is not a control (controls always can). |
| `Tooltip` | string |  | Text shown in a small box while the pointer rests on the element (empty: none). |

### Frame: Layout

| Property | Type | Default | Notes |
|---|---|---|---|
| `GridCellSize` | Vector2 | 100, 100 | Each cell's size in a Grid layout, in pixels. At least 0. |
| `GridColumns` | integer | 0 | Cells per row in a Grid layout (0: as many as fit). From 0 to 1000. |
| `Layout` | None \| Vertical \| Horizontal \| Grid | None | How the children are arranged: None (each by its Position), Vertical or Horizontal (a list) or Grid. |
| `LayoutAlignment` | Start \| Center \| End \| Stretch | Start | Where the children sit across the Layout (Stretch: the content area's full width or height). |
| `LayoutJustify` | Start \| Center \| End \| SpaceBetween | Start | Where the children sit along the Layout, or SpaceBetween to share the space out. |
| `LayoutOrder` | integer | 0 | Order in the parent's Layout (lower first; equal values keep the children's order). |
| `LayoutSpacing` | number | 0 | Pixels between the children of a Layout. From 0 to 10000. |
| `Margin` | number | 0 | Space kept around the element in the parent's Layout, in pixels. From 0 to 10000. |
| `PaddingBottom` | number | 0 | Space inside the bottom edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingLeft` | number | 0 | Space inside the left edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingRight` | number | 0 | Space inside the right edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingTop` | number | 0 | Space inside the top edge kept free of children, in pixels. From 0 to 10000. |

### Frame: Size

| Property | Type | Default | Notes |
|---|---|---|---|
| `AspectRatio` | number | 0 | Width divided by height kept whatever the parent's shape (0: free). The element shrinks to fit its Size box. From 0 to 1000. |
| `AutoSize` | None \| Width \| Height \| Both | None | Which sides grow to fit the content: text for text elements, else the children (with Padding). |
| `MaxSize` | Vector2 | 0, 0 | The largest size in pixels (0 on an axis: no limit). At least 0. |
| `MinSize` | Vector2 | 0, 0 | The smallest size in pixels (0 on an axis: no limit). At least 0. |


## Text

A label: one line, or wrapped, sized to fit with AutoSize.

36 properties besides the ones [every element](#every-element) has.

### Text: Appearance

| Property | Type | Default | Notes |
|---|---|---|---|
| `Alpha` | number | 1 | How opaque the element and everything inside it are: 0 invisible (still there) to 1 (fades whole menus). Tweenable. From 0 to 1. |
| `BorderColor` | Color | #FFFFFF | The outline's colour. Tweenable. |
| `BorderSize` | number | 0 | The outline's width in pixels (0: none), drawn inside the element's box. Tweenable. From 0 to 1000. |
| `CornerRadius` | number | 0 | Rounded corners: the radius in pixels (0: square). Tweenable. From 0 to 10000. |
| `GradientColor` | Color | #FFFFFF | The colour the background fades to. Tweenable. |
| `GradientEnabled` | boolean | false | Whether the background fades from its colour to GradientColor. |
| `GradientRotation` | number | 90 | The fade's direction in degrees: 0 left to right, 90 top to bottom. Tweenable. |
| `ShadowColor` | Color | #00000078 | The shadow's colour and strength (its alpha). Tweenable. |
| `ShadowOffset` | Vector2 | 0, 4 | How far the shadow is moved, in pixels (down is positive). Tweenable. |
| `ShadowSize` | number | 0 | A soft shadow behind the element: its blur in pixels (0: none). Tweenable. From 0 to 500. |

### Text: Behaviour

| Property | Type | Default | Notes |
|---|---|---|---|
| `Active` | boolean | false | Whether the element takes the pointer: it gets OnClick and the other pointer events and blocks the game under it (Buttons, TextBoxes and the new controls always do). |
| `ClipsChildren` | boolean | false | Whether children are cut to this element's box (a ScrollFrame always cuts). |
| `Draggable` | boolean | false | Whether the player can drag the element with the left button (it moves; OnDragStart, OnDrag and OnDragEnd follow). |
| `Modal` | boolean | false | While visible, only this element and its descendants get the pointer and keyboard focus (a dialog); the game is blocked. |
| `Selectable` | boolean | false | Whether keyboard and controller navigation (UI.SetNavigationEnabled) also stops at this element when it is not a control (controls always can). |
| `Tooltip` | string |  | Text shown in a small box while the pointer rests on the element (empty: none). |

### Text: Layout

| Property | Type | Default | Notes |
|---|---|---|---|
| `GridCellSize` | Vector2 | 100, 100 | Each cell's size in a Grid layout, in pixels. At least 0. |
| `GridColumns` | integer | 0 | Cells per row in a Grid layout (0: as many as fit). From 0 to 1000. |
| `Layout` | None \| Vertical \| Horizontal \| Grid | None | How the children are arranged: None (each by its Position), Vertical or Horizontal (a list) or Grid. |
| `LayoutAlignment` | Start \| Center \| End \| Stretch | Start | Where the children sit across the Layout (Stretch: the content area's full width or height). |
| `LayoutJustify` | Start \| Center \| End \| SpaceBetween | Start | Where the children sit along the Layout, or SpaceBetween to share the space out. |
| `LayoutOrder` | integer | 0 | Order in the parent's Layout (lower first; equal values keep the children's order). |
| `LayoutSpacing` | number | 0 | Pixels between the children of a Layout. From 0 to 10000. |
| `Margin` | number | 0 | Space kept around the element in the parent's Layout, in pixels. From 0 to 10000. |
| `PaddingBottom` | number | 0 | Space inside the bottom edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingLeft` | number | 0 | Space inside the left edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingRight` | number | 0 | Space inside the right edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingTop` | number | 0 | Space inside the top edge kept free of children, in pixels. From 0 to 10000. |

### Text: Size

| Property | Type | Default | Notes |
|---|---|---|---|
| `AspectRatio` | number | 0 | Width divided by height kept whatever the parent's shape (0: free). The element shrinks to fit its Size box. From 0 to 1000. |
| `AutoSize` | None \| Width \| Height \| Both | None | Which sides grow to fit the content: text for text elements, else the children (with Padding). |
| `MaxSize` | Vector2 | 0, 0 | The largest size in pixels (0 on an axis: no limit). At least 0. |
| `MinSize` | Vector2 | 0, 0 | The smallest size in pixels (0 on an axis: no limit). At least 0. |

### Text: Text

| Property | Type | Default | Notes |
|---|---|---|---|
| `FontWeight` | Regular \| SemiBold \| Monospace | Regular | The font: Regular, SemiBold or Monospace. |
| `LineSpacing` | number | 1 | Distance between wrapped lines, as a multiple of the font's line height (0.5 to 3). From 0.5 to 3. |
| `TextTruncate` | boolean | false | Whether text that does not fit ends with "...". |
| `TextWrapped` | boolean | false | Whether long text continues on the next lines (else one line, cut at the box). |


## Button

A clickable label with hover, press and disabled colours; OnClick runs when it is clicked.

36 properties besides the ones [every element](#every-element) has.

### Button: Appearance

| Property | Type | Default | Notes |
|---|---|---|---|
| `Alpha` | number | 1 | How opaque the element and everything inside it are: 0 invisible (still there) to 1 (fades whole menus). Tweenable. From 0 to 1. |
| `BorderColor` | Color | #FFFFFF | The outline's colour. Tweenable. |
| `BorderSize` | number | 0 | The outline's width in pixels (0: none), drawn inside the element's box. Tweenable. From 0 to 1000. |
| `CornerRadius` | number | 0 | Rounded corners: the radius in pixels (0: square). Tweenable. From 0 to 10000. |
| `GradientColor` | Color | #FFFFFF | The colour the background fades to. Tweenable. |
| `GradientEnabled` | boolean | false | Whether the background fades from its colour to GradientColor. |
| `GradientRotation` | number | 90 | The fade's direction in degrees: 0 left to right, 90 top to bottom. Tweenable. |
| `HoverColor` | Color | #00000000 | The background while the pointer is over it (fully transparent: a little lighter, automatically). Tweenable. |
| `Icon` | string |  | A picture shown left of the label (a project image "Assets/..."; empty: none). |
| `PressedColor` | Color | #00000000 | The background while it is held (fully transparent: a little darker, automatically). Tweenable. |
| `ShadowColor` | Color | #00000078 | The shadow's colour and strength (its alpha). Tweenable. |
| `ShadowOffset` | Vector2 | 0, 4 | How far the shadow is moved, in pixels (down is positive). Tweenable. |
| `ShadowSize` | number | 0 | A soft shadow behind the element: its blur in pixels (0: none). Tweenable. From 0 to 500. |

### Button: Behaviour

| Property | Type | Default | Notes |
|---|---|---|---|
| `Active` | boolean | false | Whether the element takes the pointer: it gets OnClick and the other pointer events and blocks the game under it (Buttons, TextBoxes and the new controls always do). |
| `ClipsChildren` | boolean | false | Whether children are cut to this element's box (a ScrollFrame always cuts). |
| `Draggable` | boolean | false | Whether the player can drag the element with the left button (it moves; OnDragStart, OnDrag and OnDragEnd follow). |
| `Modal` | boolean | false | While visible, only this element and its descendants get the pointer and keyboard focus (a dialog); the game is blocked. |
| `Selectable` | boolean | false | Whether keyboard and controller navigation (UI.SetNavigationEnabled) also stops at this element when it is not a control (controls always can). |
| `Tooltip` | string |  | Text shown in a small box while the pointer rests on the element (empty: none). |

### Button: Layout

| Property | Type | Default | Notes |
|---|---|---|---|
| `GridCellSize` | Vector2 | 100, 100 | Each cell's size in a Grid layout, in pixels. At least 0. |
| `GridColumns` | integer | 0 | Cells per row in a Grid layout (0: as many as fit). From 0 to 1000. |
| `Layout` | None \| Vertical \| Horizontal \| Grid | None | How the children are arranged: None (each by its Position), Vertical or Horizontal (a list) or Grid. |
| `LayoutAlignment` | Start \| Center \| End \| Stretch | Start | Where the children sit across the Layout (Stretch: the content area's full width or height). |
| `LayoutJustify` | Start \| Center \| End \| SpaceBetween | Start | Where the children sit along the Layout, or SpaceBetween to share the space out. |
| `LayoutOrder` | integer | 0 | Order in the parent's Layout (lower first; equal values keep the children's order). |
| `LayoutSpacing` | number | 0 | Pixels between the children of a Layout. From 0 to 10000. |
| `Margin` | number | 0 | Space kept around the element in the parent's Layout, in pixels. From 0 to 10000. |
| `PaddingBottom` | number | 0 | Space inside the bottom edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingLeft` | number | 0 | Space inside the left edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingRight` | number | 0 | Space inside the right edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingTop` | number | 0 | Space inside the top edge kept free of children, in pixels. From 0 to 10000. |

### Button: Size

| Property | Type | Default | Notes |
|---|---|---|---|
| `AspectRatio` | number | 0 | Width divided by height kept whatever the parent's shape (0: free). The element shrinks to fit its Size box. From 0 to 1000. |
| `AutoSize` | None \| Width \| Height \| Both | None | Which sides grow to fit the content: text for text elements, else the children (with Padding). |
| `MaxSize` | Vector2 | 0, 0 | The largest size in pixels (0 on an axis: no limit). At least 0. |
| `MinSize` | Vector2 | 0, 0 | The smallest size in pixels (0 on an axis: no limit). At least 0. |

### Button: Text

| Property | Type | Default | Notes |
|---|---|---|---|
| `FontWeight` | Regular \| SemiBold \| Monospace | Regular | The label's font: Regular, SemiBold or Monospace. |


## Image

A picture from the project's Assets (PNG or JPEG) or a camera feed, fitted with ScaleMode.

34 properties besides the ones [every element](#every-element) has.

### Image: Appearance

| Property | Type | Default | Notes |
|---|---|---|---|
| `Alpha` | number | 1 | How opaque the element and everything inside it are: 0 invisible (still there) to 1 (fades whole menus). Tweenable. From 0 to 1. |
| `BorderColor` | Color | #FFFFFF | The outline's colour. Tweenable. |
| `BorderSize` | number | 0 | The outline's width in pixels (0: none), drawn inside the element's box. Tweenable. From 0 to 1000. |
| `CornerRadius` | number | 0 | Rounded corners: the radius in pixels (0: square). Tweenable. From 0 to 10000. |
| `GradientColor` | Color | #FFFFFF | The colour the background fades to. Tweenable. |
| `GradientEnabled` | boolean | false | Whether the background fades from its colour to GradientColor. |
| `GradientRotation` | number | 90 | The fade's direction in degrees: 0 left to right, 90 top to bottom. Tweenable. |
| `ImageColor` | Color | #FFFFFF | A colour the picture is multiplied by (white: as it is; its alpha fades the picture). Tweenable. |
| `ScaleMode` | Stretch \| Fit \| Crop | Stretch | How the picture fills its box: Stretch, Fit (whole picture) or Crop (box filled). |
| `ShadowColor` | Color | #00000078 | The shadow's colour and strength (its alpha). Tweenable. |
| `ShadowOffset` | Vector2 | 0, 4 | How far the shadow is moved, in pixels (down is positive). Tweenable. |
| `ShadowSize` | number | 0 | A soft shadow behind the element: its blur in pixels (0: none). Tweenable. From 0 to 500. |

### Image: Behaviour

| Property | Type | Default | Notes |
|---|---|---|---|
| `Active` | boolean | false | Whether the element takes the pointer: it gets OnClick and the other pointer events and blocks the game under it (Buttons, TextBoxes and the new controls always do). |
| `ClipsChildren` | boolean | false | Whether children are cut to this element's box (a ScrollFrame always cuts). |
| `Draggable` | boolean | false | Whether the player can drag the element with the left button (it moves; OnDragStart, OnDrag and OnDragEnd follow). |
| `Modal` | boolean | false | While visible, only this element and its descendants get the pointer and keyboard focus (a dialog); the game is blocked. |
| `Selectable` | boolean | false | Whether keyboard and controller navigation (UI.SetNavigationEnabled) also stops at this element when it is not a control (controls always can). |
| `Tooltip` | string |  | Text shown in a small box while the pointer rests on the element (empty: none). |

### Image: Layout

| Property | Type | Default | Notes |
|---|---|---|---|
| `GridCellSize` | Vector2 | 100, 100 | Each cell's size in a Grid layout, in pixels. At least 0. |
| `GridColumns` | integer | 0 | Cells per row in a Grid layout (0: as many as fit). From 0 to 1000. |
| `Layout` | None \| Vertical \| Horizontal \| Grid | None | How the children are arranged: None (each by its Position), Vertical or Horizontal (a list) or Grid. |
| `LayoutAlignment` | Start \| Center \| End \| Stretch | Start | Where the children sit across the Layout (Stretch: the content area's full width or height). |
| `LayoutJustify` | Start \| Center \| End \| SpaceBetween | Start | Where the children sit along the Layout, or SpaceBetween to share the space out. |
| `LayoutOrder` | integer | 0 | Order in the parent's Layout (lower first; equal values keep the children's order). |
| `LayoutSpacing` | number | 0 | Pixels between the children of a Layout. From 0 to 10000. |
| `Margin` | number | 0 | Space kept around the element in the parent's Layout, in pixels. From 0 to 10000. |
| `PaddingBottom` | number | 0 | Space inside the bottom edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingLeft` | number | 0 | Space inside the left edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingRight` | number | 0 | Space inside the right edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingTop` | number | 0 | Space inside the top edge kept free of children, in pixels. From 0 to 10000. |

### Image: Size

| Property | Type | Default | Notes |
|---|---|---|---|
| `AspectRatio` | number | 0 | Width divided by height kept whatever the parent's shape (0: free). The element shrinks to fit its Size box. From 0 to 1000. |
| `AutoSize` | None \| Width \| Height \| Both | None | Which sides grow to fit the content: text for text elements, else the children (with Padding). |
| `MaxSize` | Vector2 | 0, 0 | The largest size in pixels (0 on an axis: no limit). At least 0. |
| `MinSize` | Vector2 | 0, 0 | The smallest size in pixels (0 on an axis: no limit). At least 0. |


## TextBox

A one-line text field: typing (keyboard layout, accents), placeholder, maximum length, paste; OnSubmit and OnTextChanged.

33 properties besides the ones [every element](#every-element) has.

### TextBox: Appearance

| Property | Type | Default | Notes |
|---|---|---|---|
| `Alpha` | number | 1 | How opaque the element and everything inside it are: 0 invisible (still there) to 1 (fades whole menus). Tweenable. From 0 to 1. |
| `BorderColor` | Color | #FFFFFF | The outline's colour. Tweenable. |
| `BorderSize` | number | 0 | The outline's width in pixels (0: none), drawn inside the element's box. Tweenable. From 0 to 1000. |
| `CornerRadius` | number | 0 | Rounded corners: the radius in pixels (0: square). Tweenable. From 0 to 10000. |
| `GradientColor` | Color | #FFFFFF | The colour the background fades to. Tweenable. |
| `GradientEnabled` | boolean | false | Whether the background fades from its colour to GradientColor. |
| `GradientRotation` | number | 90 | The fade's direction in degrees: 0 left to right, 90 top to bottom. Tweenable. |
| `ShadowColor` | Color | #00000078 | The shadow's colour and strength (its alpha). Tweenable. |
| `ShadowOffset` | Vector2 | 0, 4 | How far the shadow is moved, in pixels (down is positive). Tweenable. |
| `ShadowSize` | number | 0 | A soft shadow behind the element: its blur in pixels (0: none). Tweenable. From 0 to 500. |

### TextBox: Behaviour

| Property | Type | Default | Notes |
|---|---|---|---|
| `Active` | boolean | false | Whether the element takes the pointer: it gets OnClick and the other pointer events and blocks the game under it (Buttons, TextBoxes and the new controls always do). |
| `ClipsChildren` | boolean | false | Whether children are cut to this element's box (a ScrollFrame always cuts). |
| `Draggable` | boolean | false | Whether the player can drag the element with the left button (it moves; OnDragStart, OnDrag and OnDragEnd follow). |
| `Modal` | boolean | false | While visible, only this element and its descendants get the pointer and keyboard focus (a dialog); the game is blocked. |
| `Selectable` | boolean | false | Whether keyboard and controller navigation (UI.SetNavigationEnabled) also stops at this element when it is not a control (controls always can). |
| `Tooltip` | string |  | Text shown in a small box while the pointer rests on the element (empty: none). |

### TextBox: Layout

| Property | Type | Default | Notes |
|---|---|---|---|
| `GridCellSize` | Vector2 | 100, 100 | Each cell's size in a Grid layout, in pixels. At least 0. |
| `GridColumns` | integer | 0 | Cells per row in a Grid layout (0: as many as fit). From 0 to 1000. |
| `Layout` | None \| Vertical \| Horizontal \| Grid | None | How the children are arranged: None (each by its Position), Vertical or Horizontal (a list) or Grid. |
| `LayoutAlignment` | Start \| Center \| End \| Stretch | Start | Where the children sit across the Layout (Stretch: the content area's full width or height). |
| `LayoutJustify` | Start \| Center \| End \| SpaceBetween | Start | Where the children sit along the Layout, or SpaceBetween to share the space out. |
| `LayoutOrder` | integer | 0 | Order in the parent's Layout (lower first; equal values keep the children's order). |
| `LayoutSpacing` | number | 0 | Pixels between the children of a Layout. From 0 to 10000. |
| `Margin` | number | 0 | Space kept around the element in the parent's Layout, in pixels. From 0 to 10000. |
| `PaddingBottom` | number | 0 | Space inside the bottom edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingLeft` | number | 0 | Space inside the left edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingRight` | number | 0 | Space inside the right edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingTop` | number | 0 | Space inside the top edge kept free of children, in pixels. From 0 to 10000. |

### TextBox: Size

| Property | Type | Default | Notes |
|---|---|---|---|
| `AspectRatio` | number | 0 | Width divided by height kept whatever the parent's shape (0: free). The element shrinks to fit its Size box. From 0 to 1000. |
| `AutoSize` | None \| Width \| Height \| Both | None | Which sides grow to fit the content: text for text elements, else the children (with Padding). |
| `MaxSize` | Vector2 | 0, 0 | The largest size in pixels (0 on an axis: no limit). At least 0. |
| `MinSize` | Vector2 | 0, 0 | The smallest size in pixels (0 on an axis: no limit). At least 0. |

### TextBox: Text

| Property | Type | Default | Notes |
|---|---|---|---|
| `MultiLine` | boolean | false | Whether the box holds several lines (Enter starts a new line; Ctrl+Enter submits) and wraps its text. |


## ScrollFrame

A clipped area whose content scrolls with the wheel or the scroll bar; AutomaticCanvasSize grows it with its children.

40 properties besides the ones [every element](#every-element) has.

### ScrollFrame: Appearance

| Property | Type | Default | Notes |
|---|---|---|---|
| `Alpha` | number | 1 | How opaque the element and everything inside it are: 0 invisible (still there) to 1 (fades whole menus). Tweenable. From 0 to 1. |
| `BackgroundColor` | Color | #1E2026 | The background colour (alpha 0: none). Tweenable. |
| `BorderColor` | Color | #FFFFFF | The outline's colour. Tweenable. |
| `BorderSize` | number | 0 | The outline's width in pixels (0: none), drawn inside the element's box. Tweenable. From 0 to 1000. |
| `CornerRadius` | number | 0 | Rounded corners: the radius in pixels (0: square). Tweenable. From 0 to 10000. |
| `GradientColor` | Color | #FFFFFF | The colour the background fades to. Tweenable. |
| `GradientEnabled` | boolean | false | Whether the background fades from its colour to GradientColor. |
| `GradientRotation` | number | 90 | The fade's direction in degrees: 0 left to right, 90 top to bottom. Tweenable. |
| `ShadowColor` | Color | #00000078 | The shadow's colour and strength (its alpha). Tweenable. |
| `ShadowOffset` | Vector2 | 0, 4 | How far the shadow is moved, in pixels (down is positive). Tweenable. |
| `ShadowSize` | number | 0 | A soft shadow behind the element: its blur in pixels (0: none). Tweenable. From 0 to 500. |

### ScrollFrame: Behaviour

| Property | Type | Default | Notes |
|---|---|---|---|
| `Active` | boolean | false | Whether the element takes the pointer: it gets OnClick and the other pointer events and blocks the game under it (Buttons, TextBoxes and the new controls always do). |
| `ClipsChildren` | boolean | false | Whether children are cut to this element's box (a ScrollFrame always cuts). |
| `Draggable` | boolean | false | Whether the player can drag the element with the left button (it moves; OnDragStart, OnDrag and OnDragEnd follow). |
| `Modal` | boolean | false | While visible, only this element and its descendants get the pointer and keyboard focus (a dialog); the game is blocked. |
| `Selectable` | boolean | false | Whether keyboard and controller navigation (UI.SetNavigationEnabled) also stops at this element when it is not a control (controls always can). |
| `Tooltip` | string |  | Text shown in a small box while the pointer rests on the element (empty: none). |

### ScrollFrame: Layout

| Property | Type | Default | Notes |
|---|---|---|---|
| `GridCellSize` | Vector2 | 100, 100 | Each cell's size in a Grid layout, in pixels. At least 0. |
| `GridColumns` | integer | 0 | Cells per row in a Grid layout (0: as many as fit). From 0 to 1000. |
| `Layout` | None \| Vertical \| Horizontal \| Grid | None | How the children are arranged: None (each by its Position), Vertical or Horizontal (a list) or Grid. |
| `LayoutAlignment` | Start \| Center \| End \| Stretch | Start | Where the children sit across the Layout (Stretch: the content area's full width or height). |
| `LayoutJustify` | Start \| Center \| End \| SpaceBetween | Start | Where the children sit along the Layout, or SpaceBetween to share the space out. |
| `LayoutOrder` | integer | 0 | Order in the parent's Layout (lower first; equal values keep the children's order). |
| `LayoutSpacing` | number | 0 | Pixels between the children of a Layout. From 0 to 10000. |
| `Margin` | number | 0 | Space kept around the element in the parent's Layout, in pixels. From 0 to 10000. |
| `PaddingBottom` | number | 0 | Space inside the bottom edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingLeft` | number | 0 | Space inside the left edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingRight` | number | 0 | Space inside the right edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingTop` | number | 0 | Space inside the top edge kept free of children, in pixels. From 0 to 10000. |

### ScrollFrame: Scrolling

| Property | Type | Default | Notes |
|---|---|---|---|
| `AutomaticCanvasSize` | boolean | false | Whether the content grows to fit the children (CanvasSize then only sets the least). |
| `CanvasPosition` | Vector2 | 0, 0 | How far the content is scrolled, in pixels from its top-left (kept inside the content). Tweenable. |
| `CanvasSize` | Dim2 | 1, 0, 2, 0 | The scrolled content's size, relative to the ScrollFrame (default: as wide, twice as tall). |
| `ScrollBarColor` | Color | #787E8CC8 | The scroll bars' colour. |
| `ScrollBarThickness` | number | 8 | The scroll bars' thickness in pixels (0: hidden, scrolling still works). From 0 to 100. |
| `ScrollingDirection` | Vertical \| Horizontal \| Both | Vertical | Which ways it scrolls: Vertical, Horizontal or Both. |
| `ScrollingEnabled` | boolean | true | Whether the player can scroll it (scripts can always set CanvasPosition). |

### ScrollFrame: Size

| Property | Type | Default | Notes |
|---|---|---|---|
| `AspectRatio` | number | 0 | Width divided by height kept whatever the parent's shape (0: free). The element shrinks to fit its Size box. From 0 to 1000. |
| `AutoSize` | None \| Width \| Height \| Both | None | Which sides grow to fit the content: text for text elements, else the children (with Padding). |
| `MaxSize` | Vector2 | 0, 0 | The largest size in pixels (0 on an axis: no limit). At least 0. |
| `MinSize` | Vector2 | 0, 0 | The smallest size in pixels (0 on an axis: no limit). At least 0. |


## Toggle

A checkbox, switch or radio button with a label; radios with the same Group are exclusive.

41 properties besides the ones [every element](#every-element) has.

### Toggle: Appearance

| Property | Type | Default | Notes |
|---|---|---|---|
| `AccentColor` | Color | #3478F6 | The colour of the mark (or the switch's track) while on. Tweenable. |
| `Alpha` | number | 1 | How opaque the element and everything inside it are: 0 invisible (still there) to 1 (fades whole menus). Tweenable. From 0 to 1. |
| `BorderColor` | Color | #FFFFFF | The outline's colour. Tweenable. |
| `BorderSize` | number | 0 | The outline's width in pixels (0: none), drawn inside the element's box. Tweenable. From 0 to 1000. |
| `BoxColor` | Color | #3C404A | The box's (or the switch's track's) colour while off. Tweenable. |
| `CornerRadius` | number | 0 | Rounded corners: the radius in pixels (0: square). Tweenable. From 0 to 10000. |
| `GradientColor` | Color | #FFFFFF | The colour the background fades to. Tweenable. |
| `GradientEnabled` | boolean | false | Whether the background fades from its colour to GradientColor. |
| `GradientRotation` | number | 90 | The fade's direction in degrees: 0 left to right, 90 top to bottom. Tweenable. |
| `ShadowColor` | Color | #00000078 | The shadow's colour and strength (its alpha). Tweenable. |
| `ShadowOffset` | Vector2 | 0, 4 | How far the shadow is moved, in pixels (down is positive). Tweenable. |
| `ShadowSize` | number | 0 | A soft shadow behind the element: its blur in pixels (0: none). Tweenable. From 0 to 500. |

### Toggle: Behaviour

| Property | Type | Default | Notes |
|---|---|---|---|
| `Active` | boolean | false | Whether the element takes the pointer: it gets OnClick and the other pointer events and blocks the game under it (Buttons, TextBoxes and the new controls always do). |
| `ClipsChildren` | boolean | false | Whether children are cut to this element's box (a ScrollFrame always cuts). |
| `Draggable` | boolean | false | Whether the player can drag the element with the left button (it moves; OnDragStart, OnDrag and OnDragEnd follow). |
| `Modal` | boolean | false | While visible, only this element and its descendants get the pointer and keyboard focus (a dialog); the game is blocked. |
| `Selectable` | boolean | false | Whether keyboard and controller navigation (UI.SetNavigationEnabled) also stops at this element when it is not a control (controls always can). |
| `Tooltip` | string |  | Text shown in a small box while the pointer rests on the element (empty: none). |

### Toggle: Layout

| Property | Type | Default | Notes |
|---|---|---|---|
| `GridCellSize` | Vector2 | 100, 100 | Each cell's size in a Grid layout, in pixels. At least 0. |
| `GridColumns` | integer | 0 | Cells per row in a Grid layout (0: as many as fit). From 0 to 1000. |
| `Layout` | None \| Vertical \| Horizontal \| Grid | None | How the children are arranged: None (each by its Position), Vertical or Horizontal (a list) or Grid. |
| `LayoutAlignment` | Start \| Center \| End \| Stretch | Start | Where the children sit across the Layout (Stretch: the content area's full width or height). |
| `LayoutJustify` | Start \| Center \| End \| SpaceBetween | Start | Where the children sit along the Layout, or SpaceBetween to share the space out. |
| `LayoutOrder` | integer | 0 | Order in the parent's Layout (lower first; equal values keep the children's order). |
| `LayoutSpacing` | number | 0 | Pixels between the children of a Layout. From 0 to 10000. |
| `Margin` | number | 0 | Space kept around the element in the parent's Layout, in pixels. From 0 to 10000. |
| `PaddingBottom` | number | 0 | Space inside the bottom edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingLeft` | number | 0 | Space inside the left edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingRight` | number | 0 | Space inside the right edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingTop` | number | 0 | Space inside the top edge kept free of children, in pixels. From 0 to 10000. |

### Toggle: Size

| Property | Type | Default | Notes |
|---|---|---|---|
| `AspectRatio` | number | 0 | Width divided by height kept whatever the parent's shape (0: free). The element shrinks to fit its Size box. From 0 to 1000. |
| `AutoSize` | None \| Width \| Height \| Both | None | Which sides grow to fit the content: text for text elements, else the children (with Padding). |
| `MaxSize` | Vector2 | 0, 0 | The largest size in pixels (0 on an axis: no limit). At least 0. |
| `MinSize` | Vector2 | 0, 0 | The smallest size in pixels (0 on an axis: no limit). At least 0. |

### Toggle: Text

| Property | Type | Default | Notes |
|---|---|---|---|
| `FontSize` | integer | 18 | The label's size in pixels (8 to 72). From 8 to 72. |
| `Text` | string | Toggle | The label beside the box. |
| `TextColor` | Color | #FFFFFF | The label's colour. Tweenable. |

### Toggle: Toggle

| Property | Type | Default | Notes |
|---|---|---|---|
| `Checked` | boolean | false | Whether it is on. |
| `Enabled` | boolean | true | Whether the player can change it. |
| `Group` | string |  | Radio buttons with the same Group (and parent) are exclusive: checking one unchecks the others. |
| `Style` | Checkbox \| Switch \| Radio | Checkbox | Checkbox, Switch or Radio. |


## Slider

A number chosen by dragging a knob, clicking the track or the arrow keys while selected.

42 properties besides the ones [every element](#every-element) has.

### Slider: Appearance

| Property | Type | Default | Notes |
|---|---|---|---|
| `Alpha` | number | 1 | How opaque the element and everything inside it are: 0 invisible (still there) to 1 (fades whole menus). Tweenable. From 0 to 1. |
| `BorderColor` | Color | #FFFFFF | The outline's colour. Tweenable. |
| `BorderSize` | number | 0 | The outline's width in pixels (0: none), drawn inside the element's box. Tweenable. From 0 to 1000. |
| `CornerRadius` | number | 0 | Rounded corners: the radius in pixels (0: square). Tweenable. From 0 to 10000. |
| `FillColor` | Color | #3478F6 | The filled part's colour (from the start to the knob). Tweenable. |
| `GradientColor` | Color | #FFFFFF | The colour the background fades to. Tweenable. |
| `GradientEnabled` | boolean | false | Whether the background fades from its colour to GradientColor. |
| `GradientRotation` | number | 90 | The fade's direction in degrees: 0 left to right, 90 top to bottom. Tweenable. |
| `KnobColor` | Color | #FFFFFF | The knob's colour. Tweenable. |
| `KnobSize` | number | 18 | The knob's diameter in pixels. From 0 to 200. |
| `ShadowColor` | Color | #00000078 | The shadow's colour and strength (its alpha). Tweenable. |
| `ShadowOffset` | Vector2 | 0, 4 | How far the shadow is moved, in pixels (down is positive). Tweenable. |
| `ShadowSize` | number | 0 | A soft shadow behind the element: its blur in pixels (0: none). Tweenable. From 0 to 500. |
| `TrackColor` | Color | #3C404A | The track's colour. Tweenable. |

### Slider: Behaviour

| Property | Type | Default | Notes |
|---|---|---|---|
| `Active` | boolean | false | Whether the element takes the pointer: it gets OnClick and the other pointer events and blocks the game under it (Buttons, TextBoxes and the new controls always do). |
| `ClipsChildren` | boolean | false | Whether children are cut to this element's box (a ScrollFrame always cuts). |
| `Draggable` | boolean | false | Whether the player can drag the element with the left button (it moves; OnDragStart, OnDrag and OnDragEnd follow). |
| `Modal` | boolean | false | While visible, only this element and its descendants get the pointer and keyboard focus (a dialog); the game is blocked. |
| `Selectable` | boolean | false | Whether keyboard and controller navigation (UI.SetNavigationEnabled) also stops at this element when it is not a control (controls always can). |
| `Tooltip` | string |  | Text shown in a small box while the pointer rests on the element (empty: none). |

### Slider: Layout

| Property | Type | Default | Notes |
|---|---|---|---|
| `GridCellSize` | Vector2 | 100, 100 | Each cell's size in a Grid layout, in pixels. At least 0. |
| `GridColumns` | integer | 0 | Cells per row in a Grid layout (0: as many as fit). From 0 to 1000. |
| `Layout` | None \| Vertical \| Horizontal \| Grid | None | How the children are arranged: None (each by its Position), Vertical or Horizontal (a list) or Grid. |
| `LayoutAlignment` | Start \| Center \| End \| Stretch | Start | Where the children sit across the Layout (Stretch: the content area's full width or height). |
| `LayoutJustify` | Start \| Center \| End \| SpaceBetween | Start | Where the children sit along the Layout, or SpaceBetween to share the space out. |
| `LayoutOrder` | integer | 0 | Order in the parent's Layout (lower first; equal values keep the children's order). |
| `LayoutSpacing` | number | 0 | Pixels between the children of a Layout. From 0 to 10000. |
| `Margin` | number | 0 | Space kept around the element in the parent's Layout, in pixels. From 0 to 10000. |
| `PaddingBottom` | number | 0 | Space inside the bottom edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingLeft` | number | 0 | Space inside the left edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingRight` | number | 0 | Space inside the right edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingTop` | number | 0 | Space inside the top edge kept free of children, in pixels. From 0 to 10000. |

### Slider: Size

| Property | Type | Default | Notes |
|---|---|---|---|
| `AspectRatio` | number | 0 | Width divided by height kept whatever the parent's shape (0: free). The element shrinks to fit its Size box. From 0 to 1000. |
| `AutoSize` | None \| Width \| Height \| Both | None | Which sides grow to fit the content: text for text elements, else the children (with Padding). |
| `MaxSize` | Vector2 | 0, 0 | The largest size in pixels (0 on an axis: no limit). At least 0. |
| `MinSize` | Vector2 | 0, 0 | The smallest size in pixels (0 on an axis: no limit). At least 0. |

### Slider: Slider

| Property | Type | Default | Notes |
|---|---|---|---|
| `Enabled` | boolean | true | Whether the player can change it. |
| `MaxValue` | number | 1 | The value at the end of the track. |
| `MinValue` | number | 0 | The value at the start of the track. |
| `Orientation` | Horizontal \| Vertical | Horizontal | Horizontal (left to right) or Vertical (bottom to top). |
| `Step` | number | 0 | The value moves in steps of this size (0: smoothly). At least 0. |
| `Value` | number | 0 | The value, kept from MinValue to MaxValue (and on a Step). Tweenable. |


## ProgressBar

A bar filled from MinValue to Value (health, loading, experience), optionally with its percentage.

41 properties besides the ones [every element](#every-element) has.

### ProgressBar: Appearance

| Property | Type | Default | Notes |
|---|---|---|---|
| `Alpha` | number | 1 | How opaque the element and everything inside it are: 0 invisible (still there) to 1 (fades whole menus). Tweenable. From 0 to 1. |
| `BackgroundColor` | Color | #282B32 | The empty part's colour. Tweenable. |
| `BorderColor` | Color | #FFFFFF | The outline's colour. Tweenable. |
| `BorderSize` | number | 0 | The outline's width in pixels (0: none), drawn inside the element's box. Tweenable. From 0 to 1000. |
| `CornerRadius` | number | 0 | Rounded corners: the radius in pixels (0: square). Tweenable. From 0 to 10000. |
| `FillColor` | Color | #4CAF50 | The filled part's colour. Tweenable. |
| `GradientColor` | Color | #FFFFFF | The colour the background fades to. Tweenable. |
| `GradientEnabled` | boolean | false | Whether the background fades from its colour to GradientColor. |
| `GradientRotation` | number | 90 | The fade's direction in degrees: 0 left to right, 90 top to bottom. Tweenable. |
| `ShadowColor` | Color | #00000078 | The shadow's colour and strength (its alpha). Tweenable. |
| `ShadowOffset` | Vector2 | 0, 4 | How far the shadow is moved, in pixels (down is positive). Tweenable. |
| `ShadowSize` | number | 0 | A soft shadow behind the element: its blur in pixels (0: none). Tweenable. From 0 to 500. |

### ProgressBar: Behaviour

| Property | Type | Default | Notes |
|---|---|---|---|
| `Active` | boolean | false | Whether the element takes the pointer: it gets OnClick and the other pointer events and blocks the game under it (Buttons, TextBoxes and the new controls always do). |
| `ClipsChildren` | boolean | false | Whether children are cut to this element's box (a ScrollFrame always cuts). |
| `Draggable` | boolean | false | Whether the player can drag the element with the left button (it moves; OnDragStart, OnDrag and OnDragEnd follow). |
| `Modal` | boolean | false | While visible, only this element and its descendants get the pointer and keyboard focus (a dialog); the game is blocked. |
| `Selectable` | boolean | false | Whether keyboard and controller navigation (UI.SetNavigationEnabled) also stops at this element when it is not a control (controls always can). |
| `Tooltip` | string |  | Text shown in a small box while the pointer rests on the element (empty: none). |

### ProgressBar: Layout

| Property | Type | Default | Notes |
|---|---|---|---|
| `GridCellSize` | Vector2 | 100, 100 | Each cell's size in a Grid layout, in pixels. At least 0. |
| `GridColumns` | integer | 0 | Cells per row in a Grid layout (0: as many as fit). From 0 to 1000. |
| `Layout` | None \| Vertical \| Horizontal \| Grid | None | How the children are arranged: None (each by its Position), Vertical or Horizontal (a list) or Grid. |
| `LayoutAlignment` | Start \| Center \| End \| Stretch | Start | Where the children sit across the Layout (Stretch: the content area's full width or height). |
| `LayoutJustify` | Start \| Center \| End \| SpaceBetween | Start | Where the children sit along the Layout, or SpaceBetween to share the space out. |
| `LayoutOrder` | integer | 0 | Order in the parent's Layout (lower first; equal values keep the children's order). |
| `LayoutSpacing` | number | 0 | Pixels between the children of a Layout. From 0 to 10000. |
| `Margin` | number | 0 | Space kept around the element in the parent's Layout, in pixels. From 0 to 10000. |
| `PaddingBottom` | number | 0 | Space inside the bottom edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingLeft` | number | 0 | Space inside the left edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingRight` | number | 0 | Space inside the right edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingTop` | number | 0 | Space inside the top edge kept free of children, in pixels. From 0 to 10000. |

### ProgressBar: Progress

| Property | Type | Default | Notes |
|---|---|---|---|
| `MaxValue` | number | 1 | The value of a full bar. |
| `MinValue` | number | 0 | The value of an empty bar. |
| `Orientation` | Horizontal \| Vertical | Horizontal | Horizontal (fills left to right) or Vertical (bottom to top). |
| `ShowText` | boolean | false | Whether the percentage is written on the bar. |
| `Value` | number | 0 | How full it is, kept from MinValue to MaxValue. Tweenable. |

### ProgressBar: Size

| Property | Type | Default | Notes |
|---|---|---|---|
| `AspectRatio` | number | 0 | Width divided by height kept whatever the parent's shape (0: free). The element shrinks to fit its Size box. From 0 to 1000. |
| `AutoSize` | None \| Width \| Height \| Both | None | Which sides grow to fit the content: text for text elements, else the children (with Padding). |
| `MaxSize` | Vector2 | 0, 0 | The largest size in pixels (0 on an axis: no limit). At least 0. |
| `MinSize` | Vector2 | 0, 0 | The smallest size in pixels (0 on an axis: no limit). At least 0. |

### ProgressBar: Text

| Property | Type | Default | Notes |
|---|---|---|---|
| `FontSize` | integer | 16 | The percentage's size in pixels (8 to 72). From 8 to 72. |
| `TextColor` | Color | #FFFFFF | The percentage's colour. Tweenable. |


## Dropdown

A button showing the chosen option; clicking opens the list of Options above everything else.

41 properties besides the ones [every element](#every-element) has.

### Dropdown: Appearance

| Property | Type | Default | Notes |
|---|---|---|---|
| `Alpha` | number | 1 | How opaque the element and everything inside it are: 0 invisible (still there) to 1 (fades whole menus). Tweenable. From 0 to 1. |
| `BackgroundColor` | Color | #2D3038 | The button's and the list's colour. Tweenable. |
| `BorderColor` | Color | #FFFFFF | The outline's colour. Tweenable. |
| `BorderSize` | number | 0 | The outline's width in pixels (0: none), drawn inside the element's box. Tweenable. From 0 to 1000. |
| `CornerRadius` | number | 0 | Rounded corners: the radius in pixels (0: square). Tweenable. From 0 to 10000. |
| `GradientColor` | Color | #FFFFFF | The colour the background fades to. Tweenable. |
| `GradientEnabled` | boolean | false | Whether the background fades from its colour to GradientColor. |
| `GradientRotation` | number | 90 | The fade's direction in degrees: 0 left to right, 90 top to bottom. Tweenable. |
| `ShadowColor` | Color | #00000078 | The shadow's colour and strength (its alpha). Tweenable. |
| `ShadowOffset` | Vector2 | 0, 4 | How far the shadow is moved, in pixels (down is positive). Tweenable. |
| `ShadowSize` | number | 0 | A soft shadow behind the element: its blur in pixels (0: none). Tweenable. From 0 to 500. |

### Dropdown: Behaviour

| Property | Type | Default | Notes |
|---|---|---|---|
| `Active` | boolean | false | Whether the element takes the pointer: it gets OnClick and the other pointer events and blocks the game under it (Buttons, TextBoxes and the new controls always do). |
| `ClipsChildren` | boolean | false | Whether children are cut to this element's box (a ScrollFrame always cuts). |
| `Draggable` | boolean | false | Whether the player can drag the element with the left button (it moves; OnDragStart, OnDrag and OnDragEnd follow). |
| `Modal` | boolean | false | While visible, only this element and its descendants get the pointer and keyboard focus (a dialog); the game is blocked. |
| `Selectable` | boolean | false | Whether keyboard and controller navigation (UI.SetNavigationEnabled) also stops at this element when it is not a control (controls always can). |
| `Tooltip` | string |  | Text shown in a small box while the pointer rests on the element (empty: none). |

### Dropdown: Dropdown

| Property | Type | Default | Notes |
|---|---|---|---|
| `Enabled` | boolean | true | Whether the player can open it. |
| `MaxVisibleOptions` | integer | 6 | How many options the open list shows before it scrolls (1 to 50). From 1 to 50. |
| `Options` | string[] |  | The choices, in order (at most 1000, each at most 200 characters). |
| `Placeholder` | string | Choose... | Shown while nothing is chosen. |
| `Selected` | string |  | The chosen option (nil when none). Read-only. |
| `SelectedIndex` | integer | 0 | The chosen option's position in Options (1 is the first; 0: none chosen). At least 0. |

### Dropdown: Layout

| Property | Type | Default | Notes |
|---|---|---|---|
| `GridCellSize` | Vector2 | 100, 100 | Each cell's size in a Grid layout, in pixels. At least 0. |
| `GridColumns` | integer | 0 | Cells per row in a Grid layout (0: as many as fit). From 0 to 1000. |
| `Layout` | None \| Vertical \| Horizontal \| Grid | None | How the children are arranged: None (each by its Position), Vertical or Horizontal (a list) or Grid. |
| `LayoutAlignment` | Start \| Center \| End \| Stretch | Start | Where the children sit across the Layout (Stretch: the content area's full width or height). |
| `LayoutJustify` | Start \| Center \| End \| SpaceBetween | Start | Where the children sit along the Layout, or SpaceBetween to share the space out. |
| `LayoutOrder` | integer | 0 | Order in the parent's Layout (lower first; equal values keep the children's order). |
| `LayoutSpacing` | number | 0 | Pixels between the children of a Layout. From 0 to 10000. |
| `Margin` | number | 0 | Space kept around the element in the parent's Layout, in pixels. From 0 to 10000. |
| `PaddingBottom` | number | 0 | Space inside the bottom edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingLeft` | number | 0 | Space inside the left edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingRight` | number | 0 | Space inside the right edge kept free of children, in pixels. From 0 to 10000. |
| `PaddingTop` | number | 0 | Space inside the top edge kept free of children, in pixels. From 0 to 10000. |

### Dropdown: Size

| Property | Type | Default | Notes |
|---|---|---|---|
| `AspectRatio` | number | 0 | Width divided by height kept whatever the parent's shape (0: free). The element shrinks to fit its Size box. From 0 to 1000. |
| `AutoSize` | None \| Width \| Height \| Both | None | Which sides grow to fit the content: text for text elements, else the children (with Padding). |
| `MaxSize` | Vector2 | 0, 0 | The largest size in pixels (0 on an axis: no limit). At least 0. |
| `MinSize` | Vector2 | 0, 0 | The smallest size in pixels (0 on an axis: no limit). At least 0. |

### Dropdown: Text

| Property | Type | Default | Notes |
|---|---|---|---|
| `FontSize` | integer | 18 | The text size in pixels (8 to 72). From 8 to 72. |
| `TextColor` | Color | #FFFFFF | The text colour. Tweenable. |

## Every element

The members every element has (some name the types they apply to).

| Member | Notes |
|---|---|
| `AccentColor` | The colour of the mark (or the switch's track) while on. |
| `Active` | Whether the element takes the pointer: it gets OnClick and the other pointer events and blocks the game under it (Buttons, TextBoxes and the new controls always do). |
| `Alpha` | How opaque the element and everything inside it are: 0 invisible (still there) to 1 (fades whole menus). |
| `AnchorPoint` | Which point of the element sits at Position: Vector2, 0 to 1 on each axis ((0.5, 0.5): its centre). The same as GetAnchor / SetAnchor. |
| `AspectRatio` | Width divided by height kept whatever the parent's shape (0: free). The element shrinks to fit its Size box. |
| `AutoSize` | Which sides grow to fit the content: text for text elements, else the children (with Padding). |
| `AutomaticCanvasSize` | Whether the content grows to fit the children (CanvasSize then only sets the least). |
| `BackgroundColor` | The button's and the list's colour. |
| `BorderColor` | The outline's colour. |
| `BorderSize` | The outline's width in pixels (0: none), drawn inside the element's box. |
| `BoxColor` | The box's (or the switch's track's) colour while off. |
| `CanvasPosition` | How far the content is scrolled, in pixels from its top-left (kept inside the content). |
| `CanvasSize` | The scrolled content's size, relative to the ScrollFrame (default: as wide, twice as tall). |
| `Checked` | Whether it is on. |
| `ClearOnSubmit: boolean` | Whether a TextBox empties itself when Enter submits it. |
| `ClipsChildren` | Whether children are cut to this element's box (a ScrollFrame always cuts). |
| `Color: string` | Background colour "#RRGGBB" (Frame, Button and TextBox). |
| `CornerRadius` | Rounded corners: the radius in pixels (0: square). |
| `Destroy()` | Removes it and everything inside it (this Play session). |
| `Draggable` | Whether the player can drag the element with the left button (it moves; OnDragStart, OnDrag and OnDragEnd follow). |
| `Enabled: boolean` | Whether a Button can be clicked. |
| `FillColor` | The filled part's colour. |
| `FindChild(name)` | The first element directly inside it with this name, or nil. |
| `Focus()` | Gives the TextBox the keyboard: true, or false and why. |
| `Focused: boolean` | Whether the TextBox has the keyboard (read-only). |
| `FontSize: number` | Text size in pixels, 8 to 72 (Text, Button and TextBox). |
| `FontWeight` | The label's font: Regular, SemiBold or Monospace. |
| `GuiElement:GetAbsolutePosition()` | Where the element is on screen now: its top-left in GUI pixels, as last laid out (0, 0 when it was not laid out yet). |
| `GuiElement:GetAbsoluteSize()` | The element's size on screen now in GUI pixels, as last laid out. |
| `GetAnchor()` | Returns the anchor point x, y (0 to 1). |
| `GetChildren()` | The elements directly inside it, in order. |
| `GetPosition()` | Returns xScale, xOffset, yScale, yOffset. |
| `GetSize()` | Returns widthScale, widthOffset, heightScale, heightOffset. |
| `GradientColor` | The colour the background fades to. |
| `GradientEnabled` | Whether the background fades from its colour to GradientColor. |
| `GradientRotation` | The fade's direction in degrees: 0 left to right, 90 top to bottom. |
| `GridCellSize` | Each cell's size in a Grid layout, in pixels. |
| `GridColumns` | Cells per row in a Grid layout (0: as many as fit). |
| `Group` | Radio buttons with the same Group (and parent) are exclusive: checking one unchecks the others. |
| `HorizontalAlignment: string` | "Left", "Center" or "Right" (Text). |
| `HoverColor` | The background while the pointer is over it (fully transparent: a little lighter, automatically). |
| `Icon` | A picture shown left of the label (a project image "Assets/..."; empty: none). |
| `Id: number` | The element's Id (read-only). |
| `Image: string` | An Image's picture: a project path ("Assets/Images/Coin.png", PNG or JPEG), or "" for none. |
| `ImageColor` | A colour the picture is multiplied by (white: as it is; its alpha fades the picture). |
| `GuiElement:IsHovered()` | Whether the pointer is over this element now (it is the topmost element taking the pointer there). |
| `KnobColor` | The knob's colour. |
| `KnobSize` | The knob's diameter in pixels. |
| `Layout` | How the children are arranged: None (each by its Position), Vertical or Horizontal (a list) or Grid. |
| `LayoutAlignment` | Where the children sit across the Layout (Stretch: the content area's full width or height). |
| `LayoutJustify` | Where the children sit along the Layout, or SpaceBetween to share the space out. |
| `LayoutOrder` | Order in the parent's Layout (lower first; equal values keep the children's order). |
| `LayoutSpacing` | Pixels between the children of a Layout. |
| `LineSpacing` | Distance between wrapped lines, as a multiple of the font's line height (0.5 to 3). |
| `Margin` | Space kept around the element in the parent's Layout, in pixels. |
| `MaxLength: number` | The longest text a TextBox takes, 1 to 1000 (default 200). |
| `MaxSize` | The largest size in pixels (0 on an axis: no limit). |
| `MaxValue` | The value of a full bar. |
| `MaxVisibleOptions` | How many options the open list shows before it scrolls (1 to 50). |
| `MinSize` | The smallest size in pixels (0 on an axis: no limit). |
| `MinValue` | The value of an empty bar. |
| `Modal` | While visible, only this element and its descendants get the pointer and keyboard focus (a dialog); the game is blocked. |
| `MultiLine` | Whether the box holds several lines (Enter starts a new line; Ctrl+Enter submits) and wraps its text. |
| `Name: string` | The element's name (read-only). |
| `Opacity: number` | A Frame's opacity, 0 (invisible) to 1. |
| `Options` | The choices, in order (at most 1000, each at most 200 characters). |
| `Orientation` | Horizontal (fills left to right) or Vertical (bottom to top). |
| `PaddingBottom` | Space inside the bottom edge kept free of children, in pixels. |
| `PaddingLeft` | Space inside the left edge kept free of children, in pixels. |
| `PaddingRight` | Space inside the right edge kept free of children, in pixels. |
| `PaddingTop` | Space inside the top edge kept free of children, in pixels. |
| `Parent` | The element it is inside, or UI.Root (set it to move it). |
| `Placeholder` | Shown while nothing is chosen. |
| `PlaceholderText: string` | Shown dimmed while a TextBox is empty ("Press / to chat"). |
| `Position` | Where the element's AnchorPoint sits in its parent: Dim2 (xScale, xOffset, yScale, yOffset). The same as GetPosition / SetPosition. |
| `PressedColor` | The background while it is held (fully transparent: a little darker, automatically). |
| `Release()` | The TextBox lets go of the keyboard. |
| `ScaleMode` | How the picture fills its box: Stretch, Fit (whole picture) or Crop (box filled). |
| `ScrollBarColor` | The scroll bars' colour. |
| `ScrollBarThickness` | The scroll bars' thickness in pixels (0: hidden, scrolling still works). |
| `ScrollingDirection` | Which ways it scrolls: Vertical, Horizontal or Both. |
| `ScrollingEnabled` | Whether the player can scroll it (scripts can always set CanvasPosition). |
| `Selectable` | Whether keyboard and controller navigation (UI.SetNavigationEnabled) also stops at this element when it is not a control (controls always can). |
| `Selected (read-only)` | The chosen option (nil when none). |
| `SelectedIndex` | The chosen option's position in Options (1 is the first; 0: none chosen). |
| `SetAnchor(x, y)` | Which point of it sits at its Position (0 to 1 each). |
| `SetParent(parent)` | Moves it inside another element or UI.Root. |
| `SetPosition(xScale, xOffset, yScale, yOffset)` | Moves it: a fraction of the parent plus pixels, per axis. |
| `SetSize(widthScale, widthOffset, heightScale, heightOffset)` | Resizes it: a fraction of the parent plus pixels, per axis. |
| `ShadowColor` | The shadow's colour and strength (its alpha). |
| `ShadowOffset` | How far the shadow is moved, in pixels (down is positive). |
| `ShadowSize` | A soft shadow behind the element: its blur in pixels (0: none). |
| `ShowText` | Whether the percentage is written on the bar. |
| `Size` | Width and height: Dim2 (xScale, xOffset, yScale, yOffset) of the parent. The same as GetSize / SetSize. |
| `Step` | The value moves in steps of this size (0: smoothly). |
| `Style` | Checkbox, Switch or Radio. |
| `Text: string` | The label of a Text or Button; what is typed in a TextBox. |
| `TextColor: string` | The text colour "#RRGGBB" (Text, Button and TextBox). |
| `TextTruncate` | Whether text that does not fit ends with "...". |
| `TextWrapped` | Whether long text continues on the next lines (else one line, cut at the box). |
| `Tooltip` | Text shown in a small box while the pointer rests on the element (empty: none). |
| `TrackColor` | The track's colour. |
| `Type: string` | The element's type, one of UI.GetTypes() ("Frame", "Slider", ...; read-only). |
| `Value` | How full it is, kept from MinValue to MaxValue. |
| `VerticalAlignment: string` | "Top", "Middle" or "Bottom" (Text). |
| `Visible: boolean` | Whether it is drawn (and, for a Button, clickable). |
| `ZOrder: number` | Drawing order among its siblings (higher on top; a whole number). |

## Events

Each returns a Connection (`:Disconnect()`); at most 256 connections per element and event.

| Event | Notes |
|---|---|
| `OnClick(function() ... end)` | Runs the function each time the Button is clicked (this Play session). |
| `GuiElement:OnDeselected(callback)` | Runs when keyboard / controller navigation leaves the element. |
| `GuiElement:OnDrag(callback)` | Runs while a Draggable element moves (dx, dy: how far since the last time). |
| `GuiElement:OnDragEnd(callback)` | Runs when a drag ends (the button was released or the element was let go). |
| `GuiElement:OnDragStart(callback)` | Runs when a Draggable element starts following the pointer (x, y: the pointer in GUI pixels). |
| `OnFocusLost(function(submitted) ... end)` | Runs when the TextBox lets go of the keyboard (Enter, Escape, a click elsewhere). |
| `OnFocused(function() ... end)` | Runs when the TextBox gets the keyboard. |
| `OnHoverEnter(function() ... end)` | Runs when the pointer comes over the Button. |
| `OnHoverExit(function() ... end)` | Runs when the pointer leaves the Button. |
| `OnPressed(function() ... end)` | Runs when a press begins on the Button. |
| `OnReleased(function() ... end)` | Runs when the press on the Button ends (released anywhere, or let go). |
| `GuiElement:OnScroll(callback)` | Runs when the wheel turns over the element (delta: notches, up positive). The element must take the pointer (a control, or Active). |
| `GuiElement:OnSelected(callback)` | Runs when keyboard / controller navigation moves to the element. |
| `OnSubmit(function(text) ... end)` | Runs when Enter is pressed in the TextBox (next frame). |
| `GuiElement:OnValueChanged(callback)` | Runs when the player changes the element: a Slider's Value (value: the number), a Toggle's Checked (value: true or false) or a Dropdown's choice (value: SelectedIndex, option: its text). Script changes do not fire it. |
