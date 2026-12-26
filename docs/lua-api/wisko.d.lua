---@meta wisko
-- Wisko Lua API definitions for the Lua Language Server (sumneko / LuaLS), generated from the engine's API definitions
-- by `Wisko.Tests --generate-lua-api-docs`; do not edit. Add this file's folder to "workspace.library" in .luarc.json.

---Which sides of an element grow to fit its content: None, Width, Height or Both.
---@alias AutoSize "None"|"Width"|"Height"|"Both"

---A GUI font: Regular, SemiBold or Monospace.
---@alias FontWeight "Regular"|"SemiBold"|"Monospace"

---A controller axis: LeftX/LeftY/RightX/RightY from -1 to 1 (y up positive), LeftTrigger/RightTrigger from 0 to 1.
---@alias GamepadAxis "LeftX"|"LeftY"|"RightX"|"RightY"|"LeftTrigger"|"RightTrigger"

---A controller button in the standard layout (A is the bottom face button, Y the top one).
---@alias GamepadButton "A"|"B"|"X"|"Y"|"LeftBumper"|"RightBumper"|"Back"|"Start"|"Guide"|"LeftStick"|"RightStick"|"DPadUp"|"DPadRight"|"DPadDown"|"DPadLeft"

---One stick of a controller.
---@alias GamepadStick "Left"|"Right"

---Where children sit across a layout: Start, Center, End or Stretch.
---@alias LayoutAlign "Start"|"Center"|"End"|"Stretch"

---Where children sit along a layout: Start, Center, End or SpaceBetween.
---@alias LayoutJustify "Start"|"Center"|"End"|"SpaceBetween"

---How an element arranges its children: None (each by its Position), Vertical, Horizontal or Grid.
---@alias LayoutMode "None"|"Vertical"|"Horizontal"|"Grid"

---Horizontal or Vertical.
---@alias Orientation "Horizontal"|"Vertical"

---How a picture fills its box: Stretch, Fit (all of it) or Crop (box filled).
---@alias ScaleMode "Stretch"|"Fit"|"Crop"

---Which ways a ScrollFrame scrolls: Vertical, Horizontal or Both.
---@alias ScrollDirection "Vertical"|"Horizontal"|"Both"

---How a Toggle looks: Checkbox, Switch or Radio.
---@alias ToggleStyle "Checkbox"|"Switch"|"Radio"

---How a tween moves. Every field is optional.
---@class TweenInfo
---@field Time? number Seconds from start to end (default 1; 0: at once).
---@field Easing? string The curve: an Easing name such as "QuadOut" (default), "Linear", "BackOut" (see Easing.names()).
---@field Delay? number Seconds to wait before starting (default 0).
---@field RepeatCount? integer Extra times it plays after the first (default 0; -1: forever).
---@field Reverses? boolean Whether each play goes back to the start afterwards (default false).
---@field Unscaled? boolean Whether it uses real time, ignoring Time.SetTimeScale (default false).

---@class Atmosphere
---@field Enabled any Atmosphere on (off: the plain environment).
---@field SkyColor any "#RRGGBB".
---@field HorizonColor any "#RRGGBB".
---@field SkyIntensity any 0 to 3.
---@field SunColor any "#RRGGBB".
---@field SunIntensity any 0 to 4.
---@field SunElevation any Degrees above the horizon, -10 to 90.
---@field SunHeading any Compass degrees, 0 to 359.
---@field SunDiscSize any 0 to 3.
---@field AmbientColor any "#RRGGBB".
---@field AmbientIntensity any 0 to 2.
---@field FogEnabled any Fog on or off.
---@field FogColor any "#RRGGBB".
---@field FogDensity any 0 to 1.
---@field FogStart any Distance where fog begins, 0 to 1999.
---@field FogEnd any Distance where fog is full, 1 to 2000 (beyond FogStart).
---@field Haze any Distance haze, 0 to 1.
---@field Exposure any Brightness in stops, -3 to 3.
---@field Saturation any 0 to 2.
---@field Contrast any 0.5 to 1.5.
---@field AmbientMode any "Sky" (ambient from above, GroundColor from below) or "Flat" (Universal renderer).
---@field GroundColor any "#RRGGBB": ambient light from below in Sky mode (Universal renderer).
---@field ReflectionIntensity any Sky reflections on smooth and metal surfaces, 0 to 2 (Universal renderer).

---@class Audio
---@field Play function Play(path, options?) -> Sound: Plays a project WAV file (options: Volume, Pitch, Loop, Bus, Position, MinDistance, MaxDistance, Pan, FadeIn, StartTime).
---@field PlayAt function PlayAt(path, position, options?) -> Sound: Plays a sound heard from a point in the world.
---@field Preload function Preload(path): Loads a sound ahead of its first play (no hitch then).
---@field StopAll function StopAll(): Stops every sound.
---@field SetBusVolume function SetBusVolume(bus, volume): A bus's volume, 0 to 2 (Master, Music, Effects, Ambient, UI or a made one).
---@field GetBusVolume function GetBusVolume(bus) -> number: A bus's volume.
---@field SetBusMuted function SetBusMuted(bus, muted): Silences a bus (or not).
---@field CreateBus function CreateBus(name): A new bus feeding Master (up to 32).
---@field GetBuses function GetBuses() -> {string}: The bus names, Master first.
---@field SetBusEffect function SetBusEffect(bus, effect, settings | nil): LowPass/HighPass { Cutoff }, Echo { Delay, Feedback, Mix }, Reverb { Room, Damping, Mix }; nil removes it.
---@field GetSounds function GetSounds() -> {string}: The project's sounds (Assets/Sounds/*.wav).

---@class Camera
---@field Position Vector3 Where the camera is (placing it takes it from the fly controls until Stop).
---@field Rotation Vector3 x: pitch (-89 to 89, up is positive), y: yaw in degrees, z: always 0.
---@field FieldOfView any Vertical field of view in degrees (10 to 120).
---@field Forward Vector3 The direction the camera looks (set a direction to turn it).
---@field Right Vector3 The camera's right (read-only).
---@field Up Vector3 The camera's up (read-only).
---@field ViewportWidth any The view's width in pixels (read-only).
---@field ViewportHeight any The view's height in pixels (read-only).
---@field LookAt function LookAt(x, y, z): Turns the camera to look at a point.
---@field WorldToScreen function WorldToScreen(x, y, z): Returns the screen x, y of a world point and whether it is on screen.
---@field ScreenPointToRay function ScreenPointToRay(x, y): Returns the origin and direction of the ray through a screen point (e.g. the mouse).

---@class CameraPlayback
---@field Stop function Stop(): Stops the movement.
---@field OnFinished function OnFinished(function(camera) ... end): Runs when the path ends.
---@field Playing any Whether it still moves (read-only).
---@field Progress any 0 at the start, 1 at the end (read-only).

---@class Cameras
---@field Create function Create(name, options?): A named camera (Position, Rotation, LookAt, FieldOfView).
---@field Find function Find(name): A camera by name, or nil.
---@field GetAll function GetAll(): Every named camera.
---@field SetActive function SetActive(camera?, options?): Shows a camera (nil: the gameplay camera), blending over Blend seconds.
---@field GetActive function GetActive(): The camera shown, or nil for the gameplay camera.
---@field Shake function Shake(intensity, duration?, frequency?): Shakes what is shown, fading out.
---@field OnActivated function OnActivated(function(camera, previous) ... end): Runs (next frame) when the shown camera changes.
---@field CreateFeed function CreateFeed(camera, options?): Renders a camera into an image for GUI Images ("camera:Name"): true, or false and why.
---@field FeedsSupported any Whether this renderer can draw camera feeds (read-only).

---@class Canvas
---@field Width any Pixels across (read-only).
---@field Height any Pixels down (read-only).
---@field Clear function Clear(color?): Fills it with a colour ("#RRGGBB" or "#RRGGBBAA"; default: transparent).
---@field SetPixel function SetPixel(x, y, color): One pixel (0, 0 is the top left).
---@field GetPixel function GetPixel(x, y) -> string: A pixel's colour as "#RRGGBBAA".
---@field FillRect function FillRect(x, y, width, height, color): A filled rectangle (half-transparent colours blend).
---@field DrawRect function DrawRect(x, y, width, height, color, thickness?): A rectangle's outline.
---@field DrawLine function DrawLine(x1, y1, x2, y2, color, thickness?): A line with soft edges.
---@field FillCircle function FillCircle(x, y, radius, color): A filled circle with soft edges.
---@field DrawCircle function DrawCircle(x, y, radius, color, thickness?): A ring.
---@field DrawText function DrawText(text, x, y, size?, color?): Text with its top left at x, y, size pixels tall (default 16, white).
---@field DrawImage function DrawImage(path, x, y, width?, height?): A project image ("Assets/Textures/logo.png"), scaled into the rectangle (default: its own size).

---@class Chat
---@field Send function Send(text, channel?): The local player says text (default channel "General"): the message's id, or nil and why (too fast, empty).
---@field Post function Post(text, options?): The game's own message, Kind "System" (options: a channel name, or Channel and SenderName for an NPC): its id, or nil and why.
---@field OnMessage function OnMessage(function(message) ... end, channel?): Runs for every delivered message (of one channel when given), the frame after it was sent.
---@field SetFilter function SetFilter(function(message) ... end): Sees every message first: nil or true keeps it, false withholds it, a string replaces its text.
---@field CreateChannel function CreateChannel(name, options?): A new channel (MaxLength, HistorySize, PlayersCanSend).
---@field GetChannel function GetChannel(name): A channel by name, or nil.
---@field GetChannels function GetChannels(): Every channel, "General" first.
---@field GetHistory function GetHistory(channel?, count?): A channel's recent messages, oldest first.
---@field Mute function Mute(senderId): Hides a sender's messages from the local player (a message's Sender works too).
---@field Unmute function Unmute(senderId): Shows a muted sender's messages again.
---@field IsMuted function IsMuted(senderId): Whether a sender is muted.
---@field Block function Block(senderId): As Mute; a networked transport would also stop them seeing yours (Wisko is local only).
---@field Unblock function Unblock(senderId): Undoes Block.
---@field IsBlocked function IsBlocked(senderId): Whether a sender is blocked.
---@field SetPlayerName function SetPlayerName(name): The local player's chat name (not a reserved name such as "System"): true, or false and why.
---@field SetRateLimit function SetRateLimit(burst, perSecond): How fast the local player may send (default: 5 at once, then 1 per second).
---@field EnableDefaultUI function EnableDefaultUI(options?): The ready-made chat window (Channel, FontSize, Width, Height, FocusKey, Placeholder).
---@field DisableDefaultUI function DisableDefaultUI(): Removes the ready-made chat window.
---@field LocalPlayer ChatSender { Id, Name } of the person playing (read-only).
---@field Transport any "Local": messages never leave this machine (read-only).
---@field IsNetworked any false: Wisko has no networking (read-only).
---@field DefaultChannel any "General" (read-only).

---@class ChatChannel
---@field Name any The channel's name (read-only).
---@field MaxLength any The longest message (read-only).
---@field HistorySize any How many recent messages it keeps (read-only).
---@field PlayersCanSend any Whether players may send here (read-only).
---@field Count any Messages in its history (read-only).
---@field Send function Send(text): The local player says text here: the message's id, or nil and why.
---@field Post function Post(text, options?): The game's own message here (SenderName for an NPC): its id, or nil and why.
---@field OnMessage function OnMessage(function(message) ... end): Runs for every message delivered here.
---@field GetHistory function GetHistory(count?): Its recent messages, oldest first.

---@class ChatMessage
---@field Id any The message's number (unique in the session).
---@field Text any What was said (one line, cleaned).
---@field Channel any The channel's name.
---@field Sender ChatSender { Id, Name } of who sent it.
---@field Kind any "Player" (typed by a player) or "System" (the game's own Chat.Post).
---@field Time any Seconds since Play started when it was sent.
---@field Timestamp any When it was sent, in Unix seconds (UTC).

---@class ChatSender
---@field Id any "local" (the person playing), "system" or "npc:Name".
---@field Name any The name shown.

---@class Color
---@field black Color (0, 0, 0).
---@field blue Color (0, 0, 1).
---@field clear Color Fully transparent black.
---@field cyan Color (0, 1, 1).
---@field gray Color (0.5, 0.5, 0.5).
---@field green Color (0, 1, 0).
---@field magenta Color (1, 0, 1).
---@field orange Color (1, 0.5, 0).
---@field red Color (1, 0, 0).
---@field white Color (1, 1, 1).
---@field yellow Color (1, 1, 0).
---@field brighten fun(c: Color, amount: number): Color Lighter (amount > 0, towards white) or darker (amount < 0), -1 to 1.
---@field fromHSV fun(h: number, s: number, v: number, a?: number): Color A colour from hue (degrees), saturation and value (0 to 1).
---@field fromHex fun(hex: string): Color A colour from "#RGB", "#RRGGBB" or "#RRGGBBAA".
---@field fromRGB fun(r: number, g: number, b: number, a?: number): Color A colour from 0 to 255 per channel (alpha 0 to 1, default 1).
---@field lerp fun(a: Color, b: Color, t: number): Color a + (b - a) * t per channel.
---@field new fun(r: number, g: number, b: number, a?: number): Color A colour from r, g, b (and a, default 1), each 0 to 1.
---@field toHSV fun(c: Color): number, number, number Hue (degrees), saturation and value.
---@field toHex fun(c: Color): string "#RRGGBB" (or "#RRGGBBAA" when not opaque).
---@field withAlpha fun(c: Color, a: number): Color The same colour with another alpha.

---@class Connection
---@field Connected any Whether the function is still connected (read-only).
---@field Disconnect function Disconnect(): Stops the function from running (doing it again does nothing).

---@class Contact
---@field Point Vector3 Where the two touch (read-only).
---@field Normal Vector3 The surface direction pointing toward this object; nil for a trigger (read-only).
---@field RelativeVelocity Vector3 How fast this object moves relative to the other at the contact (read-only).
---@field IsEnvironment any Whether the other side is the environment (read-only).

---@class DebugDraw
---@field Line function Line(a, b, color?, seconds?): A line from a to b ("#RRGGBB"; 0 seconds: this frame).
---@field Ray function Ray(origin, direction, color?, seconds?): A line from origin along direction.
---@field Sphere function Sphere(center, radius, color?, seconds?): Three circles around a point.
---@field Box function Box(center, size, color?, seconds?, rotation?): A box's edges.
---@field Point function Point(point, size?, color?, seconds?): A small cross.
---@field Path function Path(points, color?, seconds?): Lines through points (a list, a Path or a navigation path).
---@field Clear function Clear(): Removes every debug line.
---@field Count any Lines shown now (read-only).

---@class Decals
---@field Spawn function Spawn(position, normal, options?) -> ScriptObject?: Places a decal on whatever surface lies under the point (within Depth); returns that object, or nil.

---@class Dim2
---@field fromOffset fun(x: number, y: number): Dim2|number[] Pixels only.
---@field fromScale fun(x: number, y: number): Dim2|number[] Fractions of the parent only.
---@field lerp fun(a: Dim2|number[], b: Dim2|number[], t: number): Dim2|number[] a + (b - a) * t per component.
---@field new fun(xScale?: number, xOffset?: number, yScale?: number, yOffset?: number): Dim2|number[] A Dim2; no arguments for all zeros.

---@class Easing
---@field evaluate fun(name: string, t: number): number The eased fraction for t (clamped to 0..1) along the named curve.
---@field names fun(): string[] Every curve's name, sorted.

---@class Events
---@field On function On(name, function(...) ... end): Runs the function for every event of this name (this script's).
---@field Emit function Emit(name, ...): Sends an event with values (nil, booleans, numbers, strings, vectors, objects, GUI elements, plain tables: copied) to every script; delivered next frame.

---@class Game
---@field Name any The game's name (an exported game: its product name; the editor: the export settings' name, else the project's name). Read-only.
---@field Version any The game's version, such as "1.0.0" (the editor: the export settings' version, else ""). Read-only.
---@field IsExported any True in an exported game, false in the editor's Play. Read-only.
---@field Fullscreen any Whether the game fills the screen; set it to switch (an exported game remembers the player's choice).
---@field Quit function Quit(): Ends the game after this frame (an exported game closes its window; the editor leaves Play).

---@class GameCamera
---@field Name any Its name (read-only).
---@field Position Vector3 Where it is.
---@field Rotation Vector3 x: pitch, y: yaw (degrees); it never rolls.
---@field Forward Vector3 Where it looks (read-only).
---@field FieldOfView any Vertical field of view, 10 to 120 degrees.
---@field Active any Whether it is the camera shown (read-only).
---@field Exists any Whether it still exists (read-only).
---@field Following any Whether it follows an object (read-only).
---@field HasFeed any Whether it renders into an image (read-only).
---@field LookAt function LookAt(point): Turns it to look at a point or object.
---@field Follow function Follow(object, options?): Follows an object every frame (Offset, LookAt, LookOffset, Smoothing).
---@field StopFollowing function StopFollowing(): Stays where it is.
---@field PlayPath function PlayPath(path, options?): Moves along a Path (Duration or Speed, LookAt, Loop, Easing).
---@field StopPath function StopPath(): Stops its path.
---@field CreateFeed function CreateFeed(options?): Renders it into an image for GUI Images ("camera:Name"; Width, Height).
---@field Destroy function Destroy(): Removes it (the gameplay camera is shown if it was active).

---@class GameSave
---@field Save function Save(slot, data, options?): Saves plain data in a slot (Version, Metadata): true, or false and why.
---@field Load function Load(slot): The data and its info { Slot, Version, SavedAt, Metadata, Recovered }, or nil and why.
---@field Exists function Exists(slot): Whether the slot has a save.
---@field Delete function Delete(slot): Removes a slot: true, or false and why.
---@field List function List(): Every slot's info.
---@field GetInfo function GetInfo(slot): A slot's info (without loading its data), or nil and why.
---@field Available any Whether saving is possible (the game has a project folder; read-only).

---@class GameTime
---@field Day any The day, from 1 (read-only).
---@field Hour any The hour of the day, 0 up to 24 with its fraction (read-only).
---@field Minute any The minute of the hour (read-only).
---@field TimeOfDay any 0 at midnight, 0.5 at noon (read-only).
---@field TotalHours any Game hours since day 1, 00:00 (read-only).
---@field DayLength any Real seconds per game day at scale 1.
---@field Scale any How fast the clock runs (1 normal, 0 stopped).
---@field Paused any Whether the clock stands still.
---@field Pause function Pause(): Stops the clock.
---@field Resume function Resume(): Starts it again.
---@field Set function Set(day, hour): Jumps to a day and hour.
---@field At function At(hour, function(day) ... end): Runs every day when the clock passes that hour.
---@field After function After(hours, function() ... end): Runs once after that many game hours.
---@field Every function Every(hours, function() ... end): Runs every that many game hours.
---@field OnHourChanged function OnHourChanged(function(hour, day) ... end): Runs when a new hour begins.
---@field OnDayChanged function OnDayChanged(function(day) ... end): Runs when a new day begins.
---@field IsBetween function IsBetween(fromHour, toHour): Whether the time of day is in that range (wraps past midnight).
---@field Clock function Clock(): The time as "HH:MM".
---@field GetState function GetState(): The clock as plain data (for GameSave).
---@field SetState function SetState(state): Puts a saved clock back.

---@class Graphics
---@field Renderer any "Universal" or "Classic" (read-only: the project chooses it).
---@field Quality any "Low", "Medium", "High", "Ultra" or "Custom".
---@field ToneMapping any "None", "Neutral" or "Filmic".
---@field Bloom any Glow around very bright things.
---@field BloomThreshold any 0 to 10.
---@field BloomIntensity any 0 to 5.
---@field BloomRadius any 0 to 1.
---@field Vignette any Darker edges.
---@field VignetteIntensity any 0 to 1.
---@field AmbientOcclusion any Soft contact shadows in corners.
---@field AmbientOcclusionIntensity any 0 to 4.
---@field Temperature any White balance, -1 (cool) to 1 (warm).
---@field Tint any White balance, -1 (green) to 1 (magenta).
---@field Shadows any Real-time shadows.
---@field ShadowDistance any Studs from the camera that the sun's shadows reach, 10 to 2000.
---@field Stats RenderStats The latest frame's render statistics: a new table each read (read-only; nil = not measured).

---@class GuiElement
---@field Id any The element's Id (read-only).
---@field Name any The element's name (read-only).
---@field Type any The element's type, one of UI.GetTypes() ("Frame", "Slider", ...; read-only).
---@field Visible any Whether it is drawn (and, for a Button, clickable).
---@field Parent GuiElement The element it is inside, or UI.Root (set it to move it).
---@field Destroy function Destroy(): Removes it and everything inside it (this Play session).
---@field SetParent function SetParent(parent): Moves it inside another element or UI.Root.
---@field GetChildren function GetChildren(): The elements directly inside it, in order.
---@field FindChild function FindChild(name): The first element directly inside it with this name, or nil.
---@field ZOrder any Drawing order among its siblings (higher on top; a whole number).
---@field SetPosition function SetPosition(xScale, xOffset, yScale, yOffset): Moves it: a fraction of the parent plus pixels, per axis.
---@field SetSize function SetSize(widthScale, widthOffset, heightScale, heightOffset): Resizes it: a fraction of the parent plus pixels, per axis.
---@field GetPosition function GetPosition(): Returns xScale, xOffset, yScale, yOffset.
---@field GetSize function GetSize(): Returns widthScale, widthOffset, heightScale, heightOffset.
---@field GetAnchor function GetAnchor(): Returns the anchor point x, y (0 to 1).
---@field SetAnchor function SetAnchor(x, y): Which point of it sits at its Position (0 to 1 each).
---@field Color any Background colour "#RRGGBB" (Frame, Button and TextBox).
---@field Opacity any A Frame's opacity, 0 (invisible) to 1.
---@field HorizontalAlignment any "Left", "Center" or "Right" (Text).
---@field VerticalAlignment any "Top", "Middle" or "Bottom" (Text).
---@field Image any An Image's picture: a project path ("Assets/Images/Coin.png", PNG or JPEG), or "" for none.
---@field OnClick function OnClick(function() ... end): Runs the function each time the Button is clicked (this Play session).
---@field OnPressed function OnPressed(function() ... end): Runs when a press begins on the Button.
---@field OnReleased function OnReleased(function() ... end): Runs when the press on the Button ends (released anywhere, or let go).
---@field OnHoverEnter function OnHoverEnter(function() ... end): Runs when the pointer comes over the Button.
---@field OnHoverExit function OnHoverExit(function() ... end): Runs when the pointer leaves the Button.
---@field PlaceholderText any Shown dimmed while a TextBox is empty ("Press / to chat").
---@field MaxLength any The longest text a TextBox takes, 1 to 1000 (default 200).
---@field ClearOnSubmit any Whether a TextBox empties itself when Enter submits it.
---@field Focused any Whether the TextBox has the keyboard (read-only).
---@field Focus function Focus(): Gives the TextBox the keyboard: true, or false and why.
---@field Release function Release(): The TextBox lets go of the keyboard.
---@field OnSubmit function OnSubmit(function(text) ... end): Runs when Enter is pressed in the TextBox (next frame).
---@field OnFocusLost function OnFocusLost(function(submitted) ... end): Runs when the TextBox lets go of the keyboard (Enter, Escape, a click elsewhere).
---@field OnFocused function OnFocused(function() ... end): Runs when the TextBox gets the keyboard.
---@field FontWeight FontWeight The label's font: Regular, SemiBold or Monospace.
---@field HoverColor Color The background while the pointer is over it (fully transparent: a little lighter, automatically).
---@field Icon string A picture shown left of the label (a project image "Assets/..."; empty: none).
---@field PressedColor Color The background while it is held (fully transparent: a little darker, automatically).
---@field BackgroundColor Color The button's and the list's colour.
---@field Enabled boolean Whether the player can open it.
---@field FontSize integer The text size in pixels (8 to 72).
---@field MaxVisibleOptions integer How many options the open list shows before it scrolls (1 to 50).
---@field Options string[] The choices, in order (at most 1000, each at most 200 characters).
---@field Placeholder string Shown while nothing is chosen.
---@field Selected string? The chosen option (nil when none).
---@field SelectedIndex integer The chosen option's position in Options (1 is the first; 0: none chosen).
---@field TextColor Color The text colour.
---@field Active boolean Whether the element takes the pointer: it gets OnClick and the other pointer events and blocks the game under it (Buttons, TextBoxes and the new controls always do).
---@field Alpha number How opaque the element and everything inside it are: 0 invisible (still there) to 1 (fades whole menus).
---@field AspectRatio number Width divided by height kept whatever the parent's shape (0: free). The element shrinks to fit its Size box.
---@field AutoSize AutoSize Which sides grow to fit the content: text for text elements, else the children (with Padding).
---@field BorderColor Color The outline's colour.
---@field BorderSize number The outline's width in pixels (0: none), drawn inside the element's box.
---@field ClipsChildren boolean Whether children are cut to this element's box (a ScrollFrame always cuts).
---@field CornerRadius number Rounded corners: the radius in pixels (0: square).
---@field Draggable boolean Whether the player can drag the element with the left button (it moves; OnDragStart, OnDrag and OnDragEnd follow).
---@field GradientColor Color The colour the background fades to.
---@field GradientEnabled boolean Whether the background fades from its colour to GradientColor.
---@field GradientRotation number The fade's direction in degrees: 0 left to right, 90 top to bottom.
---@field GridCellSize Vector2 Each cell's size in a Grid layout, in pixels.
---@field GridColumns integer Cells per row in a Grid layout (0: as many as fit).
---@field Layout LayoutMode How the children are arranged: None (each by its Position), Vertical or Horizontal (a list) or Grid.
---@field LayoutAlignment LayoutAlign Where the children sit across the Layout (Stretch: the content area's full width or height).
---@field LayoutJustify LayoutJustify Where the children sit along the Layout, or SpaceBetween to share the space out.
---@field LayoutOrder integer Order in the parent's Layout (lower first; equal values keep the children's order).
---@field LayoutSpacing number Pixels between the children of a Layout.
---@field Margin number Space kept around the element in the parent's Layout, in pixels.
---@field MaxSize Vector2 The largest size in pixels (0 on an axis: no limit).
---@field MinSize Vector2 The smallest size in pixels (0 on an axis: no limit).
---@field Modal boolean While visible, only this element and its descendants get the pointer and keyboard focus (a dialog); the game is blocked.
---@field PaddingBottom number Space inside the bottom edge kept free of children, in pixels.
---@field PaddingLeft number Space inside the left edge kept free of children, in pixels.
---@field PaddingRight number Space inside the right edge kept free of children, in pixels.
---@field PaddingTop number Space inside the top edge kept free of children, in pixels.
---@field Selectable boolean Whether keyboard and controller navigation (UI.SetNavigationEnabled) also stops at this element when it is not a control (controls always can).
---@field ShadowColor Color The shadow's colour and strength (its alpha).
---@field ShadowOffset Vector2 How far the shadow is moved, in pixels (down is positive).
---@field ShadowSize number A soft shadow behind the element: its blur in pixels (0: none).
---@field Tooltip string Text shown in a small box while the pointer rests on the element (empty: none).
---@field AnchorPoint Vector2 Which point of the element sits at Position: Vector2, 0 to 1 on each axis ((0.5, 0.5): its centre). The same as GetAnchor / SetAnchor.
---@field Position Dim2|number[] Where the element's AnchorPoint sits in its parent: Dim2 (xScale, xOffset, yScale, yOffset). The same as GetPosition / SetPosition.
---@field Size Dim2|number[] Width and height: Dim2 (xScale, xOffset, yScale, yOffset) of the parent. The same as GetSize / SetSize.
---@field GetAbsolutePosition fun(self: GuiElement): Vector2 Where the element is on screen now: its top-left in GUI pixels, as last laid out (0, 0 when it was not laid out yet).
---@field GetAbsoluteSize fun(self: GuiElement): Vector2 The element's size on screen now in GUI pixels, as last laid out.
---@field IsHovered fun(self: GuiElement): boolean Whether the pointer is over this element now (it is the topmost element taking the pointer there).
---@field OnDeselected fun(self: GuiElement, callback: fun()): Connection Runs when keyboard / controller navigation leaves the element.
---@field OnDrag fun(self: GuiElement, callback: fun(x: any, y: any, dx: any, dy: any)): Connection Runs while a Draggable element moves (dx, dy: how far since the last time).
---@field OnDragEnd fun(self: GuiElement, callback: fun(x: any, y: any)): Connection Runs when a drag ends (the button was released or the element was let go).
---@field OnDragStart fun(self: GuiElement, callback: fun(x: any, y: any)): Connection Runs when a Draggable element starts following the pointer (x, y: the pointer in GUI pixels).
---@field OnScroll fun(self: GuiElement, callback: fun(delta: any)): Connection Runs when the wheel turns over the element (delta: notches, up positive). The element must take the pointer (a control, or Active).
---@field OnSelected fun(self: GuiElement, callback: fun()): Connection Runs when keyboard / controller navigation moves to the element.
---@field OnValueChanged fun(self: GuiElement, callback: fun(value: any, option: any)): Connection Runs when the player changes the element: a Slider's Value (value: the number), a Toggle's Checked (value: true or false) or a Dropdown's choice (value: SelectedIndex, option: its text). Script changes do not fire it.
---@field ImageColor Color A colour the picture is multiplied by (white: as it is; its alpha fades the picture).
---@field ScaleMode ScaleMode How the picture fills its box: Stretch, Fit (whole picture) or Crop (box filled).
---@field BackgroundColor Color The empty part's colour.
---@field FillColor Color The filled part's colour.
---@field FontSize integer The percentage's size in pixels (8 to 72).
---@field MaxValue number The value of a full bar.
---@field MinValue number The value of an empty bar.
---@field Orientation Orientation Horizontal (fills left to right) or Vertical (bottom to top).
---@field ShowText boolean Whether the percentage is written on the bar.
---@field TextColor Color The percentage's colour.
---@field Value number How full it is, kept from MinValue to MaxValue.
---@field AutomaticCanvasSize boolean Whether the content grows to fit the children (CanvasSize then only sets the least).
---@field BackgroundColor Color The background colour (alpha 0: none).
---@field CanvasPosition Vector2 How far the content is scrolled, in pixels from its top-left (kept inside the content).
---@field CanvasSize Dim2|number[] The scrolled content's size, relative to the ScrollFrame (default: as wide, twice as tall).
---@field ScrollBarColor Color The scroll bars' colour.
---@field ScrollBarThickness number The scroll bars' thickness in pixels (0: hidden, scrolling still works).
---@field ScrollingDirection ScrollDirection Which ways it scrolls: Vertical, Horizontal or Both.
---@field ScrollingEnabled boolean Whether the player can scroll it (scripts can always set CanvasPosition).
---@field Enabled boolean Whether the player can change it.
---@field FillColor Color The filled part's colour (from the start to the knob).
---@field KnobColor Color The knob's colour.
---@field KnobSize number The knob's diameter in pixels.
---@field MaxValue number The value at the end of the track.
---@field MinValue number The value at the start of the track.
---@field Orientation Orientation Horizontal (left to right) or Vertical (bottom to top).
---@field Step number The value moves in steps of this size (0: smoothly).
---@field TrackColor Color The track's colour.
---@field Value number The value, kept from MinValue to MaxValue (and on a Step).
---@field FontWeight FontWeight The font: Regular, SemiBold or Monospace.
---@field LineSpacing number Distance between wrapped lines, as a multiple of the font's line height (0.5 to 3).
---@field TextTruncate boolean Whether text that does not fit ends with "...".
---@field TextWrapped boolean Whether long text continues on the next lines (else one line, cut at the box).
---@field MultiLine boolean Whether the box holds several lines (Enter starts a new line; Ctrl+Enter submits) and wraps its text.
---@field AccentColor Color The colour of the mark (or the switch's track) while on.
---@field BoxColor Color The box's (or the switch's track's) colour while off.
---@field Checked boolean Whether it is on.
---@field FontSize integer The label's size in pixels (8 to 72).
---@field Group string Radio buttons with the same Group (and parent) are exclusive: checking one unchecks the others.
---@field Style ToggleStyle Checkbox, Switch or Radio.
---@field Text string The label beside the box.
---@field TextColor Color The label's colour.

---@class GuiRoot
---@field GetChildren function GetChildren(): The top-level elements, in order.
---@field FindChild function FindChild(name): The first top-level element with this name, or nil.

---@class Input
---@field IsKeyDown function IsKeyDown(name): Returns true while the named key is held.
---@field IsKeyPressed function IsKeyPressed(name): Returns true only in the frame the key went down.
---@field IsKeyReleased function IsKeyReleased(name): Returns true only in the frame the key went up.
---@field IsMouseButtonDown function IsMouseButtonDown(name): Returns true while the mouse button is held ("Left", "Right", "Middle").
---@field IsMouseButtonPressed function IsMouseButtonPressed(name): Returns true only in the frame the button went down.
---@field IsMouseButtonReleased function IsMouseButtonReleased(name): Returns true only in the frame the button went up.
---@field mouseX any Cursor x in window pixels (from the left).
---@field mouseY any Cursor y in window pixels (from the top).
---@field mouseDeltaX any Cursor movement this frame, x.
---@field mouseDeltaY any Cursor movement this frame, y (down is positive).
---@field scrollDelta any Vertical scroll this frame.
---@field GetMousePosition function GetMousePosition(): Returns the cursor's x, y in window pixels.
---@field GetAxis function GetAxis(negativeKey, positiveKey): -1, 0 or 1 from two held keys (GetAxis("A", "D")).
---@field SetMouseLocked function SetMouseLocked(locked): Locks and hides the cursor for mouse look (mouseDeltaX / Y keep moving); Stop frees it.
---@field MouseLocked any Whether a script has locked the mouse (read-only).
---@field IsTyping any Whether a GUI TextBox has the keyboard (scripts then see no keys; read-only).
---@field AddBinding fun(name: string, binding: string) Adds one binding to an action (making the action when it has none yet).
---@field BindAction fun(name: string, bindings: string[]) Binds an action to inputs, replacing its bindings: key names ("W", "Space"), "Mouse:Left", "Gamepad:A", or a controller axis direction ("Gamepad:LeftY+", "Gamepad:LeftX-", "Gamepad:RightTrigger"). Actions belong to the Play session: every script sees them; Stop forgets them.
---@field GetActionAxis fun(negative: string, positive: string): number positive's value minus negative's, -1 to 1: GetActionAxis("Left", "Right") for steering.
---@field GetActionBindings fun(name: string): string[] The action's bindings in their canonical spelling (empty when it has none).
---@field GetActionNames fun(): string[] Every action's name, sorted.
---@field GetActionValue fun(name: string): number How far the action is held, 0 to 1 (keys and buttons: 0 or 1; a stick or trigger: how far, past the dead zone).
---@field GetCursorVisible fun(): boolean? What a script set with SetCursorVisible, or nil for the game's own setting.
---@field GetGamepadAxis fun(axis: GamepadAxis, gamepad?: integer): number The axis, with the dead zone: sticks -1 to 1 (y up positive), triggers 0 to 1; 0 without a controller.
---@field GetGamepadDeadZone fun(): number The controller dead zone (default 0.2).
---@field GetGamepadName fun(gamepad?: integer): string? The controller's name as the system reports it, or nil when none is connected there.
---@field GetGamepadStick fun(stick: GamepadStick, gamepad?: integer): Vector2 The stick as a Vector2 (x right, y up), with a round dead zone; (0, 0) without a controller.
---@field GetGamepads fun(): integer[] The connected controllers' slots (1 to 4), in order.
---@field GetKeyLabel fun(key: string): string What the keyboard layout prints on a physical key, for showing players ("Z" for "W" on AZERTY); the key's name when the layout does not say (Space, F1...).
---@field GetKeyNames fun(): string[] Every key name Input understands.
---@field GetKeysPressed fun(): string[] The keys that went down this frame (for "press a key" rebinding screens).
---@field GetTextInput fun(): string The text typed this frame, as characters from the keyboard layout (AZERTY, accents...); empty while a GUI TextBox has the keyboard.
---@field IsActionDown fun(name: string): boolean Whether any of the action's inputs is held (an axis past halfway). An action nobody bound answers false (with one warning).
---@field IsActionPressed fun(name: string): boolean True only in the frame the action went down.
---@field IsActionReleased fun(name: string): boolean True only in the frame the action went up.
---@field IsGamepadButtonDown fun(button: GamepadButton, gamepad?: integer): boolean Whether the controller button is held.
---@field IsGamepadButtonPressed fun(button: GamepadButton, gamepad?: integer): boolean True only in the frame the controller button went down.
---@field IsGamepadButtonReleased fun(button: GamepadButton, gamepad?: integer): boolean True only in the frame the controller button went up.
---@field IsGamepadConnected fun(gamepad?: integer): boolean Whether a controller is connected in that slot (1 to 4, default 1).
---@field RemoveAction fun(name: string): boolean Forgets an action and its bindings. Returns whether there was one.
---@field SetCursorVisible fun(visible?: boolean?) Shows (true) or hides (false) the cursor over the game while the mouse is not locked; nil goes back to the game's own setting. Stop puts it back.
---@field SetGamepadDeadZone fun(deadZone: number) Sets the controller dead zone (0 to 0.95, default 0.2): stick movement smaller than this counts as none.

---@class Joint
---@field Type any "Weld", "Hinge" or "BallSocket" (read-only).
---@field Active any Whether the solver holds it now (enabled, both objects still there; read-only).
---@field Destroyed any Whether it was destroyed (read-only).
---@field Enabled any False lets the objects move freely (it keeps its frames); true holds them again.
---@field CollideConnected any Whether the two objects still collide with each other (default false).
---@field PartA ScriptObject The first object (read-only).
---@field PartB ScriptObject The second object, or nil for a fixed point in the world (read-only).
---@field Angle any A hinge's angle in degrees from where it was made (read-only).
---@field MotorEnabled any Hinge: drive it at MotorSpeed.
---@field MotorSpeed any Hinge: the motor's target speed in degrees per second.
---@field MotorMaxTorque any Hinge: the most torque the motor may use.
---@field LimitsEnabled any Hinge: keep Angle within LowerAngle..UpperAngle.
---@field LowerAngle any Hinge limit in degrees (-180 to 180).
---@field UpperAngle any Hinge limit in degrees (-180 to 180).
---@field Destroy function Destroy(): Removes the joint for good (the objects move freely).

---@class Light
---@field Type any "Point", "Spot" or "Directional" (a new type starts from its defaults).
---@field Enabled any On or off.
---@field Color any "#RRGGBB".
---@field Intensity any 0 to 100000 (a white surface 1 stud away gets Intensity / distance²).
---@field Range any Studs it reaches, 0.1 to 1000 (Point and Spot).
---@field Angle any Spot cone in degrees, 1 to 179.
---@field InnerAngle any Full-brightness cone in degrees (at most Angle).
---@field CastShadows any Shadows from this light (Spot and Point; limited by the quality level).

---@class Material
---@field Preset any The editor preset it matches ("Plastic", "Metal", "Glass", "Neon", "Toon", ...) or "Custom"; setting it applies that preset.
---@field ApplyPreset function ApplyPreset(name): Applies an editor preset (keeps colour, textures and tiling).
---@field Reset function Reset(): Back to the default material (a model: its imported materials).
---@field Shading any "Lit", "SimpleLit", "Unlit" or "Toon".
---@field Tint any "#RRGGBB" multiplied with the object's Color (white: unchanged).
---@field Metallic any 0 (plastic, stone) to 1 (metal).
---@field Roughness any 0 (mirror smooth) to 1 (matte).
---@field Opacity any 0 to 1; see-through when AlphaMode is "Blend".
---@field AlphaMode any "Opaque", "Mask" (cut-out at AlphaCutoff) or "Blend" (see-through).
---@field AlphaCutoff any 0 to 1 (Mask).
---@field EmissiveColor any "#RRGGBB": the colour it glows (black: no glow).
---@field EmissiveIntensity any Glow strength, 0 to 100 (above 1 blooms when Bloom is on).
---@field NormalStrength any Normal map strength, 0 to 4.
---@field OcclusionStrength any Occlusion map strength, 0 to 1.
---@field ToonBands any Light bands of Toon shading, 2 to 8.
---@field Outline any A drawn outline (stylized; not the editor's selection outline).
---@field OutlineColor any "#RRGGBB".
---@field OutlineThickness any In studs, 0.005 to 2.
---@field FlatShading any Faceted look.
---@field DoubleSided any Both sides of its faces drawn.
---@field CastShadows any It casts shadows.
---@field ReceiveShadows any Shadows fall on it.
---@field BaseColorTexture any A project image path ("Assets/Textures/brick.png") or nil.
---@field NormalTexture any A project image path or nil (OpenGL convention: green up).
---@field MetallicRoughnessTexture any A project image path or nil (green: roughness, blue: metallic).
---@field OcclusionTexture any A project image path or nil (red: occlusion).
---@field EmissiveTexture any A project image path or nil.
---@field UvMode any "Mesh" or "Studs" (textures tile by world size on primitives).
---@field UvScaleX any Texture tiling across, 0.01 to 1000.
---@field UvScaleY any Texture tiling down, 0.01 to 1000.
---@field UvOffsetX any Texture offset across in repeats, -10000 to 10000 (animate it to scroll a texture).
---@field Slot any The slot this view changes (from object:GetMaterial), nil for object.Material (read-only).
---@field UvOffsetY any Texture offset down in repeats, -10000 to 10000.

---@class Materials
---@field Names function Names() -> { string }: The shared materials' names, sorted.
---@field Get function Get(name) -> table?: A shared material's values (Name, Path and the Material keys: Shading, Tint, Metallic, Roughness, ...), or nil.

---@class Matrix4
---@field fromTRS fun(position: Vector3, rotation: Quaternion|Vector3, scale: Vector3): Matrix4 Translation * rotation * scale.
---@field identity fun(): Matrix4 The identity matrix.
---@field inverse fun(m: Matrix4): Matrix4? The inverse, or nil when it has none.
---@field mul fun(a: Matrix4, b: Matrix4): Matrix4 a * b.
---@field new fun(values: number...): Matrix4 A matrix from sixteen numbers, row by row.
---@field rotation fun(rotation: Quaternion|Vector3): Matrix4 A rotation from a Quaternion or Euler degrees (a Vector3, as object Rotation).
---@field scale fun(scale: Vector3): Matrix4 A scale.
---@field transformDirection fun(m: Matrix4, direction: Vector3): Vector3 A direction transformed (no translation).
---@field transformPoint fun(m: Matrix4, point: Vector3): Vector3 A point transformed (with the perspective divide).
---@field translation fun(position: Vector3): Matrix4 A translation.
---@field transpose fun(m: Matrix4): Matrix4 Rows and columns swapped.

---@class NavAgent
---@field SetDestination function SetDestination(point): Finds a path there now: true, or false and why.
---@field Follow function Follow(object, distance?): Follows a moving object, stopping about distance studs from it (re-paths as it moves).
---@field Patrol function Patrol(points, options?): Walks a route of points (Loop, PingPong, Wait, StartIndex).
---@field Stop function Stop(): Stops (no destination).
---@field Update function Update(dt?): One step: moves the object (by its Move mode) and returns the status and the velocity it wants.
---@field GetPath function GetPath(): The current path's points.
---@field OnArrived function OnArrived(function(agent) ... end): Runs when it reaches its destination (from Update).
---@field OnFailed function OnFailed(function(reason, agent) ... end): Runs when no path is found or it is stuck.
---@field OnWaypoint function OnWaypoint(function(index, agent) ... end): Runs when it passes a corner of its path.
---@field DrawPath function DrawPath(color?, seconds?): Draws its current path as debug lines.
---@field Destroy function Destroy(): Ends the agent (it also ends with its object or script).
---@field Status any "Idle", "Moving", "Arrived" or "Failed" (read-only).
---@field RemainingDistance any Studs left along the path (read-only).
---@field Velocity Vector3 The velocity it wants now (read-only).
---@field Destination Vector3 Where it is going, or nil (read-only).
---@field Target ScriptObject The object it follows, or nil (read-only).
---@field FailureReason any Why it failed, or nil (read-only).
---@field Speed any Top speed in studs per second.
---@field Acceleration any How quickly it reaches its speed.
---@field StoppingDistance any How close to the destination counts as arrived.
---@field Radius any How much room it keeps from other agents.
---@field Patrolling any Whether it walks a Patrol route (read-only).
---@field Exists any Whether the agent still exists (read-only).
---@field Object ScriptObject The object it walks (read-only).

---@class Navigation
---@field Build function Build(options?): Bakes the walkable grid (Min, Max, CellSize, AgentRadius, AgentHeight, MaxClimb, MaxSlope, IgnoreTags, ...); returns its info.
---@field GetInfo function GetInfo(): The grid's size, walkable cells and areas (baked with the defaults on first use).
---@field Update function Update(center, size): Bakes the cells in a box again (a door opened, something was built).
---@field SetBlocked function SetBlocked(center, size, blocked): Marks a box not walkable (true) or walkable again (false).
---@field FindPath function FindPath(from, to, options?): { Points, Length, Complete } between points or objects, or nil and why (AllowPartial).
---@field IsReachable function IsReachable(from, to): Whether a walk exists: true, or false and why.
---@field IsWalkable function IsWalkable(point): Whether a point is on walkable ground, and its height.
---@field GetNearestWalkable function GetNearestWalkable(point, maxDistance?): The nearest walkable point, or nil.
---@field Raycast function Raycast(from, to): Whether a straight walk from a to b stays on walkable ground.
---@field DrawPath function DrawPath(path, color?, seconds?): Draws a path's points as debug lines.
---@field DrawGrid function DrawGrid(center, radius?, seconds?): Draws the walkable cells around a point as debug lines.
---@field CreateAgent function CreateAgent(object, options?): An agent that walks the object along paths (Speed, Move "Velocity"/"Transform"/"None", FaceYawOffset, ...); call agent:Update(dt) every frame.

---@class Noise
---@field Perlin function Perlin(x, y?, z?, seed?): Smooth noise in about -1..1; the same seed, the same field.
---@field Fractal function Fractal(x, y?, z?, options?): Octaves of Perlin noise (Octaves, Persistence, Lacunarity, Scale, Seed), about -1..1.

---@class PartSound
---@field Play function Play(): Starts it (again from the beginning).
---@field Stop function Stop(fadeSeconds?): Stops it, at once or fading out.
---@field Pause function Pause(): Pauses it where it is.
---@field Resume function Resume(): Continues a paused sound.
---@field Clip any The project WAV file ("Assets/Sounds/engine.wav").
---@field Volume any 0 to 4 (1 = as recorded).
---@field Pitch any Speed and pitch, 0.1 to 4.
---@field Loop any Plays again when it ends.
---@field PlayOnStart any Starts when Play starts.
---@field Spatial any Heard from the object (louder near, panned); off: the same everywhere.
---@field MinDistance any Full level within this many studs.
---@field MaxDistance any Silent beyond this many studs.
---@field Bus any "Effects", "Music", "Ambient", "UI" or "Master".
---@field IsPlaying any Whether it plays now (read-only).

---@class ParticleEmitter
---@field Position Vector3 Where it spawns (with FollowCamera: an offset from the camera).
---@field Area Vector3 The size of the box particles spawn in.
---@field Velocity Vector3 Particles' starting velocity.
---@field Rate any Particles per second.
---@field Lifetime any Seconds a particle lives.
---@field Spread any Random speed in any direction, as a fraction of Velocity.
---@field Gravity any How much the world's gravity pulls particles.
---@field Color any "#RRGGBB".
---@field Size any Width in studs.
---@field Length any Streak length along the motion (0: square particles).
---@field FollowCamera any Spawn around the camera (rain, snow).
---@field MaxParticles any Most particles alive at once.
---@field Enabled any Whether it spawns particles.
---@field Count any Particles alive (read-only).
---@field Exists any Whether it still exists (read-only).
---@field Burst function Burst(count): Spawns that many particles now.
---@field Clear function Clear(): Removes its particles.
---@field Destroy function Destroy(): Removes the emitter.

---@class Particles
---@field CreateEmitter function CreateEmitter(options?): A particle emitter (Position, Area, Rate, Lifetime, Velocity, Spread, Gravity, Color, Size, Length, FollowCamera, MaxParticles).
---@field Count any Particles alive in the session (read-only).

---@class Path
---@field GetPointAtDistance function GetPointAtDistance(distance): The point that far along the path.
---@field GetTangentAtDistance function GetTangentAtDistance(distance): The direction of travel there (length 1).
---@field GetPointAt function GetPointAt(t): The point at t (0 start, 1 end; by distance).
---@field GetTangentAt function GetTangentAt(t): The direction of travel at t.
---@field GetClosestDistance function GetClosestDistance(point): The distance along the path of the point nearest to a point, and that point.
---@field GetControlPoints function GetControlPoints(): The points it was made from (copies).
---@field Reverse function Reverse(): The same curve the other way.
---@field Draw function Draw(color?, seconds?): Draws the curve as debug lines.
---@field Length any Its length in studs (read-only).
---@field Closed any Whether it loops round (read-only).
---@field Type any "CatmullRom", "Linear" or "Bezier" (read-only).
---@field Count any How many points it was made from (read-only).

---@class PathFollower
---@field Pause function Pause(): Stops where it is (resume later).
---@field Resume function Resume(): Goes on.
---@field Stop function Stop(): Ends it for good.
---@field Reverse function Reverse(): Turns round where it is.
---@field OnFinished function OnFinished(function(follower) ... end): Runs when it reaches the end (not looping).
---@field OnLooped function OnLooped(function(follower) ... end): Runs each time it loops or turns round.
---@field Speed any Studs per second.
---@field Distance any How far along the path it is.
---@field Direction any 1 forward, -1 backward (read-only).
---@field Paused any Whether it is paused (read-only).
---@field Finished any Whether it ended (read-only).
---@field Object ScriptObject The object it moves (read-only).
---@field Path Path The path (read-only).

---@class PathLibrary
---@field new function new(points, options?): A path through points (Type "CatmullRom", "Linear" or "Bezier"; Closed).
---@field Follow function Follow(object, path, options?): Moves an object along a path every frame (Speed, Loop, PingPong, Orient, Mode).

---@class Perception
---@field InFieldOfView function InFieldOfView(observer, target, degrees, range?): Whether a target is within the observer's view cone (and range): inView, angle, distance.
---@field HasLineOfSight function HasLineOfSight(from, to, filter?): Whether nothing solid is between two points or objects: clear, and what is in the way.
---@field CanSee function CanSee(observer, target, options?): Range, view cone and line of sight together (FieldOfView, Range, EyeOffset, Filter): seen, info.
---@field FindVisible function FindVisible(observer, options?): The objects the observer sees now (OnlyTags, IgnoreTags narrow them).
---@field CreateSensor function CreateSensor(observer, options?): Watches for objects coming into and out of view (OnDetected, OnLost, Memory, Debug).
---@field EmitNoise function EmitNoise(position, options?): A noise listeners within Radius hear next frame (Kind, Source, Loudness, Data).
---@field OnNoise function OnNoise(listener, function(noise, listener) ... end, options?): Runs for every noise the listener hears (Hearing multiplies the radius).

---@class Physics
---@field Raycast function Raycast(x, y, z, dx, dy, dz, maxDistance, filter?): The nearest Part or environment along a ray, or nil (vectors may replace the numbers; filter: an object to ignore, or { Ignore, IgnoreTags, OnlyTags, IgnoreTriggers, IgnoreEnvironment, CollisionGroup }).
---@field RaycastAll function RaycastAll(x, y, z, dx, dy, dz, maxDistance, filter?): Everything along a ray, nearest first (at most 1000 results).
---@field SphereCast function SphereCast(x, y, z, dx, dy, dz, radius, maxDistance, filter?): The first thing a moving sphere meets, or nil.
---@field OverlapSphere function OverlapSphere(x, y, z, radius, filter?): The objects inside a sphere, and whether it reaches the environment.
---@field OverlapBox function OverlapBox(x, y, z, sizeX, sizeY, sizeZ, rx?, ry?, rz?, filter?): The objects inside a (turned) box, and whether it reaches the environment.
---@field Gravity Vector3 The world's gravity in studs per second squared (set a vector to change it until Stop).
---@field SetGroupsCollide function SetGroupsCollide(groupA, groupB, collide): Whether objects of two collision groups touch (every group touches every group until told otherwise).
---@field GroupsCollide function GroupsCollide(groupA, groupB): Whether two collision groups touch.
---@field GetCollisionGroups function GetCollisionGroups(): The session's collision groups by name (Default first).
---@field CreateWeld function CreateWeld(a, b?): A physical joint keeping a and b (or a and the world) in their current relative pose.
---@field CreateHinge function CreateHinge(a, b?, point, axis): A physical hinge at a world point around an axis (doors, wheels, windmills); motor and limits optional.
---@field CreateBallSocket function CreateBallSocket(a, b?, point): A physical joint sharing a world point, free to turn (chains, pendulums, trailers).

---@class Quaternion
---@field identity Quaternion No rotation (0, 0, 0, 1).
---@field angle fun(a: Quaternion, b: Quaternion): number Degrees between two orientations (0 to 180).
---@field dot fun(a: Quaternion, b: Quaternion): number The dot product.
---@field fromAxisAngle fun(axis: Vector3, degrees: number): Quaternion A turn of degrees about axis.
---@field fromEuler fun(x: number|Vector3, y?: number?, z?: number?): Quaternion The orientation of an object with this Rotation (degrees): three numbers or a Vector3.
---@field inverse fun(q: Quaternion): Quaternion The opposite rotation.
---@field lookRotation fun(direction: Vector3, up?: Vector3?): Quaternion The rotation whose forward (0, 0, -1, as object Forward) points along direction, up as close to up (default (0, 1, 0)) as possible.
---@field mul fun(a: Quaternion, b: Quaternion): Quaternion Both rotations (b first, then a): a * b.
---@field new fun(x?: number, y?: number, z?: number, w?: number): Quaternion A quaternion from four numbers; no arguments for the identity.
---@field normalize fun(q: Quaternion): Quaternion Length 1.
---@field rotate fun(q: Quaternion, v: Vector3): Vector3 v turned by q: q * v.
---@field slerp fun(a: Quaternion, b: Quaternion, t: number): Quaternion Spherical interpolation from a to b (the short way).
---@field toEuler fun(q: Quaternion): Vector3 The Rotation (degrees, each -180 to 180) that draws with this orientation.

---@class Random
---@field Number function Number(min?, max?): A number in 0..1 (1 excluded), 0..max or min..max.
---@field Integer function Integer(min, max): A whole number from min to max (both included).
---@field Bool function Bool(probability?): true with that probability (0.5).
---@field Choice function Choice(list): One item of a list.
---@field Weighted function Weighted(entries): An item by weight: { {item, weight}, ... } or { item = weight }.
---@field Shuffle function Shuffle(list): Shuffles the list in place (and returns it).
---@field UnitVector function UnitVector(): A random direction of length 1.
---@field PointInBox function PointInBox(min, max): A point inside a box.
---@field PointInCircle function PointInCircle(radius): A point (x, 0, z) within radius of the origin.
---@field Clone function Clone(): A generator that continues from this one's state.
---@field GetState function GetState(): The state as plain data (for GameSave).
---@field SetState function SetState(state): Continues from a state GetState gave.
---@field Seed any The seed it started from (read-only).

---@class RandomLibrary
---@field new function new(seed?): A generator: a whole number or string seed gives the same sequence every time.

---@class RaycastResult
---@field Object ScriptObject The Part hit, or nil for the environment (read-only).
---@field IsEnvironment any Whether the ray hit the environment, e.g. the baseplate (read-only).
---@field Distance any How far along the ray the hit is (read-only).
---@field Point Vector3 Where the ray hit (read-only x, y, z).
---@field Normal Vector3 The surface direction where it hit (read-only x, y, z).

---@class ReflectionProbe
---@field Resolution any Pixels per cube face: 64, 128 or 256.
---@field Realtime any Captured all the time (one face per frame) instead of once.
---@field Intensity any How strongly the captured scene is reflected, 0 to 2.

---@class RenderStats
---@field Available any Whether a frame has been rendered (false headless: every measurement is nil).
---@field Renderer any "Universal", "Classic" or "None".
---@field Backend any "OpenGL" or "Metal".
---@field Frame any Frames rendered this session.
---@field DrawCalls any Every draw call: surfaces, shadow maps and post passes (nil on Classic).
---@field SurfaceDrawCalls any Draw calls of the main view's surfaces and sky.
---@field ShadowDrawCalls any Draw calls into shadow maps and the depth prepass.
---@field PostPasses any Post-processing passes (bloom, composite, FXAA, depth copy).
---@field VisibleObjects any Objects gathered for the frame (before culling).
---@field ObjectsDrawn any Object draws in the main view.
---@field ObjectsCulled any Objects left out by frustum culling.
---@field Lights any Lights in the frame (at most 64).
---@field Triangles any Triangles drawn in the main view.
---@field ShadowMapsRendered any Shadow maps redrawn this frame.
---@field MaterialChanges any Draws whose material differed from the draw before (OpenGL).
---@field TextureBinds any Texture binds of the surface draws (OpenGL).
---@field ProgramChanges any Shader switches between surface draws (OpenGL).
---@field CollectMs any CPU ms gathering objects and lights.
---@field SceneCpuMs any CPU ms submitting the 3D view.
---@field UpdateCpuMs any CPU ms of the update (scripts, physics, editor).
---@field FrameCpuMs any CPU ms of update plus rendering (presenting excluded).
---@field GpuMs any GPU ms of the 3D view (OpenGL timer queries, a few frames late; nil on Metal).
---@field GpuBytes any Bytes of render targets, shadow maps and renderer textures.
---@field Textures any Material textures on the GPU.
---@field Meshes any Meshes on the GPU (models, primitives, environment).
---@field Programs any Shader programs.
---@field ManagedBytes any Managed (GC) memory of the process.
---@field AverageFrameCpuMs any FrameCpuMs averaged over the last 60 frames.
---@field AverageGpuMs any GpuMs averaged over the last 60 frames.
---@field AverageDrawCalls any DrawCalls averaged over the last 60 frames.

---@class Scene
---@field Find function Find(name): The first object with this name (scene order), or nil.
---@field FindAll function FindAll(name): Every object with this name, as a list (empty when none).
---@field FindById function FindById(id): The object with this Id, or nil.
---@field Create function Create(type, name? | options?, anchored?, isTrigger?): A new Part ("Block", "Cylinder", "Wedge", "Sphere", "Pyramid"); anchored by default; gone at Stop. Options: Name, Anchored, IsTrigger, Position, Rotation, Size, Color, CanCollide, GravityEnabled, Friction, Mass, Visible, RotationLocked, LinearVelocity, GravityScale, CollisionGroup, Tags, Attributes.
---@field GetAll function GetAll(): Every object in the scene, in scene order.
---@field FindByType function FindByType(type): The first object of this Type ("Block", "Sphere", ..., "Model"), or nil.
---@field FindAllByType function FindAllByType(type): Every object of this Type, as a list.
---@field FindByTag function FindByTag(tag): The first object with this tag, or nil.
---@field FindAllByTag function FindAllByTag(tag): Every object with this tag, as a list.
---@field Count function Count(): How many objects the scene has.
---@field CountByType function CountByType(type): How many objects of this Type the scene has.
---@field CountByTag function CountByTag(tag): How many objects have this tag.

---@class ScriptHandle
---@field Active any Whether the attached script still runs (read-only).
---@field Path any The script's path in the project (read-only).
---@field Detach function Detach(): Stops the script (its OnDestroy runs).

---@class ScriptObject
---@field Name any The object's name (a Part's can be changed while playing; still readable once destroyed).
---@field Transform Transform Position, rotation and scale of the object.
---@field Material Material Its surface: shading, metallic, roughness, glow, transparency, textures (Universal renderer; until Stop).
---@field Light Light The light it gives, or nil (AddLight gives it one).
---@field Sprite Sprite Shown as a 2D picture or text in the world instead of its shape, or nil (AddSprite makes it one).
---@field Sound PartSound Its own sound (a project WAV file), or nil (AddSound gives it one).
---@field ReflectionProbe ReflectionProbe Its reflection probe settings, or nil.
---@field Canvas Canvas The picture a canvas sprite shows, to draw on, or nil (AddCanvas makes it one).
---@field Particles ParticleEmitter Its own particle effect's emitter (it follows the object), or nil (AddParticles gives it one).
---@field DecalCount any Decals on it (read-only; at most 128, the oldest go first).
---@field MaterialCount any Its material slots: a model's materials, 1 for a primitive (read-only).
---@field Id any The object's Id in this Play session (read-only; still readable once destroyed).
---@field Type any The shape ("Block", "Sphere", ...) or "Model" (read-only).
---@field Exists any Whether the object is still in the scene (read-only).
---@field Anchored any Anchored Parts are not moved by physics; unanchoring one makes it fall from where it is.
---@field GravityEnabled any Whether gravity pulls the Part while it is unanchored.
---@field CanCollide any Whether the Part collides with others.
---@field IsTrigger any A trigger detects overlaps (OnTrigger...) and never blocks anything.
---@field Collider any Its collision shape: "Default" (a primitive's shape; a model: none), "Box", "Sphere", "Capsule", "ConvexHull", "Mesh", "Compound" or "Auto".
---@field CanTouch any Touches with it raise OnTouched / trigger events (off: it still collides, silently).
---@field CanQuery any Raycasts and overlap queries find it (off: they pass through it).
---@field ContinuousCollision any Sweeps a fast moving body between steps so it cannot pass through thin walls.
---@field Friction any Surface friction, 0 (slippery) to 1 (grippy).
---@field Mass any The mass physics uses; set a number, or nil for Auto.
---@field LinearVelocity Vector3 Velocity in units per second; on an anchored Part it moves the Part on its own (a moving platform).
---@field AngularVelocity Vector3 Spin in degrees per second; on an anchored Part it turns the Part on its own (spinning machinery).
---@field SurfaceVelocity Vector3 Anchored Parts only: a conveyor surface carrying what rests on it at this velocity, while the Part stays put.
---@field GravityScale any How strongly gravity pulls it (1 normal, 0 floats, negative falls up); Play only.
---@field LinearDamping any Drag on its movement per second (0 none; velocity keeps e^-damping each second).
---@field AngularDamping any Drag on its spin per second (0 none).
---@field CollisionGroup any Its collision group ("Default"); Physics.SetGroupsCollide decides which groups touch.
---@field Forward Vector3 Its forward direction in the world (local -Z; read-only).
---@field Right Vector3 Its right direction in the world (local +X; read-only).
---@field Up Vector3 Its up direction in the world (local +Y; read-only).
---@field Color any The Part's colour "#RRGGBB" (a model's tint).
---@field Visible any Whether the Part is drawn (it still collides and is found while hidden).
---@field IsSleeping any Whether physics has put the moving body to sleep (read-only).
---@field RotationLocked any Physics never turns the Part (a character stays upright); scripts still can.
---@field Parent ScriptObject The object it follows (SetParent), or nil; setting it keeps the current offset.
---@field ApplyImpulse function ApplyImpulse(x, y, z): Pushes an unanchored Part: its velocity changes by impulse / mass.
---@field ApplyForce function ApplyForce(x, y, z): Pushes an unanchored Part during this frame (apply it every frame to keep pushing).
---@field ApplyTorque function ApplyTorque(x, y, z): Turns an unanchored Part during this frame (around the world axes).
---@field ApplyImpulseAtPoint function ApplyImpulseAtPoint(impulse, point): An instant push at a world point (two vectors or six numbers): moves and turns it.
---@field ApplyAngularImpulse function ApplyAngularImpulse(x, y, z): An instant turn around the world axes.
---@field Wake function Wake(): Wakes a sleeping body.
---@field AddTag function AddTag(tag): Gives the object a tag (Scene.FindAllByTag finds it; at most 32).
---@field RemoveTag function RemoveTag(tag): Takes a tag off.
---@field HasTag function HasTag(tag): Whether the object has the tag.
---@field GetTags function GetTags(): Its tags, as a list.
---@field SetAttribute function SetAttribute(name, value): Stores a number, string or boolean on the object (nil removes it); every script sees it.
---@field GetAttribute function GetAttribute(name): A stored value, or nil.
---@field HasAttribute function HasAttribute(name): Whether the value is stored.
---@field RemoveAttribute function RemoveAttribute(name): Removes a stored value.
---@field GetAttributes function GetAttributes(): Every stored value, as a table name -> value.
---@field GetBounds function GetBounds(): The smallest world box around its shape: min and max corners.
---@field Clone function Clone(name?): A copy in the running scene (no scripts; gone at Stop).
---@field AttachScript function AttachScript(path): Runs a script from Assets/Scripts on the object while playing ("Spin.lua").
---@field Destroy function Destroy(): Removes the object from the running scene now (Stop brings an authored one back).
---@field AddLight function AddLight([type]): Gives it a light: "Point" (default), "Spot" or "Directional"; returns object.Light.
---@field AddSound function AddSound(path, options?): Gives it a sound (options: Volume, Pitch, Loop, Spatial, MinDistance, MaxDistance, Bus, PlayOnStart); returns object.Sound. It plays on Sound:Play().
---@field RemoveSound function RemoveSound(): Stops and removes its sound.
---@field AddReflectionProbe function AddReflectionProbe(options?): Makes its box a reflection probe area (Resolution 64/128/256, Realtime, Intensity): shiny surfaces inside reflect the scene around them.
---@field RemoveReflectionProbe function RemoveReflectionProbe(): No longer a reflection probe.
---@field AddCanvas function AddCanvas(width, height, options?): Shows it as a picture width x height pixels (8 to 1024) that scripts draw on (options: Sprite settings such as Facing); returns object.Canvas. The picture lasts until Stop.
---@field AddParticles function AddParticles(effect?, options?): Gives it its own particle effect, emitting now and following it: a preset ("Fire", "Smoke", "Sparks", "Rain", "Snow", "Dust", "Magic", "Fountain", "Exhaust"), an effect asset ("Assets/Effects/Fire.particles.json") or the default; options are ParticleEmitter settings. Returns object.Particles.
---@field RemoveParticles function RemoveParticles(): Removes its particle effect (its particles go at once).
---@field GetSharedMaterial function GetSharedMaterial(slot?) -> string?: The shared material a material slot uses (1 = the first), or nil: its own.
---@field SetSharedMaterial function SetSharedMaterial(name, slot?): Gives a material slot a shared material's values (see Materials.Names()) until Stop; nil: its own again, keeping the values.
---@field AddDecal function AddDecal(position, normal, options?) -> boolean: Projects a picture onto its surface at a world point facing out along normal (options: Texture, Size or Width/Height, Depth, Rotation, Color, Opacity); true when it landed.
---@field ClearDecals function ClearDecals(): Removes every decal on it.
---@field AddSprite function AddSprite(options?): Shows it as a 2D picture (Texture, atlas, Fps) or text (Text) facing the camera; returns object.Sprite.
---@field RemoveSprite function RemoveSprite(): Shows its own shape again.
---@field GetMaterial function GetMaterial(slot) -> Material: One material slot (a number from 1 or a material name): changes only that slot (object.Material changes all).
---@field GetMaterialNames function GetMaterialNames() -> {string}: Its material slots' names in order (a primitive: {"Material 1"}).
---@field RemoveLight function RemoveLight(): Takes its light away (object.Light becomes nil).
---@field IsGrounded function IsGrounded(maxDistance?): Whether it stands on something within maxDistance (0.15) below it; also the surface as a RaycastResult.
---@field SetParent function SetParent(parent, offsetPosition?, offsetRotation?, bone?): Follows parent (or one of a model parent's bones) every frame after physics (nil lets go); this Play session only.
---@field GetChildren function GetChildren(): The objects that follow it (SetParent), as a list.
---@field GetScript function GetScript(name): What one of its scripts returned (return M), or nil and why.
---@field OnDestroyed function OnDestroyed(function(object) ... end): Runs the function once after the object is destroyed (next frame).
---@field ApplyForceAtPoint function ApplyForceAtPoint(force, point): Pushes at a world point during this frame: moves and turns it (wheels, thrusters).
---@field GetVelocityAtPoint function GetVelocityAtPoint(point): How fast a world point fixed to it moves now (velocity plus spin).
---@field GetMass function GetMass(): The mass physics uses now (Mass, or density x volume on Auto).
---@field Rotate function Rotate(x, y, z, space?): Turns it by degrees around its own axes ("Local", default) or the world's ("World").
---@field RotateAround function RotateAround(pivot, axis, degrees): Swings it around a world point and axis (its position too).
---@field LookAt function LookAt(point, up?): Turns it so its Forward points at a world point.
---@field PointToWorld function PointToWorld(localPoint): A point in its own space, in world space.
---@field PointToLocal function PointToLocal(worldPoint): A world point, in its own space.
---@field VectorToWorld function VectorToWorld(localVector): A direction in its own axes, in world axes.
---@field VectorToLocal function VectorToLocal(worldVector): A world direction, in its own axes.
---@field IgnoreCollisionWith function IgnoreCollisionWith(other, ignore?): It and other pass through each other (true, default) or collide again (false).
---@field OnAttributeChanged function OnAttributeChanged(name, function(value, object) ... end): Runs the function (next frame) each time that attribute changes.
---@field HasAnimations function HasAnimations(): Whether it is an imported model with animation clips.
---@field GetAnimations function GetAnimations(): Its model's clips as a list of { Name, Duration (seconds), Index }.
---@field PlayAnimation function PlayAnimation(name, options?): Plays a clip (name or number); options Loop, Speed, FadeTime, StartTime, Restart. True, or false and why.
---@field CrossFadeAnimation function CrossFadeAnimation(name, fadeTime, options?): Blends from what shows now to a clip over fadeTime seconds. True, or false and why.
---@field StopAnimation function StopAnimation(fadeTime?): Back to the rest pose (at once, or fading over fadeTime seconds).
---@field PauseAnimation function PauseAnimation(): Freezes the animation where it is.
---@field ResumeAnimation function ResumeAnimation(): Continues a paused animation.
---@field RestartAnimation function RestartAnimation(): Plays the current clip again from its start.
---@field SetAnimationSpeed function SetAnimationSpeed(speed): Playback speed of the current clip (1 as authored, 0 holds, negative backwards).
---@field SetAnimationLooping function SetAnimationLooping(loop): Whether the current clip loops or plays once.
---@field GetAnimationTime function GetAnimationTime(): Where the current clip is, in seconds.
---@field SetAnimationTime function SetAnimationTime(seconds): Moves the current clip to a time (wrapped when looping).
---@field GetAnimationLength function GetAnimationLength(name?): A clip's length in seconds (the current clip's without a name), or nil.
---@field GetCurrentAnimation function GetCurrentAnimation(): The name of the clip playing or fading in, or nil.
---@field IsAnimationPlaying function IsAnimationPlaying(name?): Whether a clip (or that clip) is playing: not paused, not finished.
---@field OnAnimationFinished function OnAnimationFinished(function(name, object) ... end): Runs the function (next frame) when the current clip, playing once, ends.
---@field Teleport function Teleport(position, rotation?, options?): Moves it at once, its physics body too (KeepVelocity, RotateVelocity); what follows it comes along.
---@field GetBones function GetBones(): A model's bone names (empty for a Part).
---@field HasBone function HasBone(name): Whether its model has that bone.
---@field GetBoneTransform function GetBoneTransform(name): A bone's world position and rotation in the pose shown now, or nil and why.
---@field OnTriggerEntered function OnTriggerEntered(function(other, trigger) ... end): Runs when something starts overlapping this trigger (any script can listen).
---@field OnTriggerExited function OnTriggerExited(function(other, trigger) ... end): Runs when something stops overlapping this trigger.

---@class Sensor
---@field OnDetected function OnDetected(function(object, sensor) ... end): Runs when an object comes into view.
---@field OnLost function OnLost(function(object, sensor) ... end): Runs when an object is lost from view (after Memory seconds) or destroyed.
---@field GetDetected function GetDetected(): The objects detected now.
---@field IsDetected function IsDetected(object): Whether this object is detected now.
---@field Update function Update(): Looks now instead of at the next interval.
---@field Destroy function Destroy(): Ends the sensor.
---@field Enabled any Whether it looks (off: everything is lost).
---@field Debug any Draws its view cone and lines to what it sees.
---@field Range any How far it sees.
---@field FieldOfView any The view cone's full angle in degrees.
---@field Count any How many objects are detected (read-only).
---@field Exists any Whether the sensor still exists (read-only).
---@field Observer ScriptObject The object that sees (read-only).

---@class Sound
---@field Stop function Stop(fadeSeconds?): Stops it, at once or fading out.
---@field Pause function Pause(): Pauses it.
---@field Resume function Resume(): Continues it.
---@field Volume any 0 to 4.
---@field Pitch any 0.1 to 4.
---@field Loop any Plays again when it ends.
---@field Position Vector3 Where it is heard from; nil: flat.
---@field Pan any -1 (left) to 1 (right) for a flat sound.
---@field Time any Seconds into the sound (set it to jump).
---@field IsPlaying any Whether it plays now (read-only; false once it ended).
---@field Length any The sound's length in seconds (read-only).
---@field Bus any Its bus (read-only).
---@field Path any Its project file (read-only).

---@class Sprite
---@field Texture any A project image, or nil (a rectangle in its colour).
---@field Columns any Atlas columns (1 to 64).
---@field Rows any Atlas rows (1 to 64).
---@field Frame any The frame shown (0 = top-left); the first frame when animating.
---@field LastFrame any Animating: the last frame (0: the atlas's last).
---@field Fps any Frames per second, 0 (still) to 120.
---@field Loop any Animating: starts over at the end.
---@field Facing any "Billboard" (faces the camera), "Upright" (turns about its up axis) or "Fixed" (turned with the object).
---@field Opacity any 0 to 1.
---@field Additive any Glows over what is behind instead of covering it.
---@field Lit any The scene's light darkens and colours it (off: its own colours).
---@field Text any Text shown instead of the image (its height is the object's Size.Y; colour: the object's Color).
---@field TextBackground any A dark panel behind the text.

---@class Time
---@field deltaTime any Seconds since the last frame (same as Update's dt).
---@field elapsedTime any Seconds since Play began.
---@field frameCount any Frames played so far (0 in Start).
---@field fixedDeltaTime any The physics step in seconds (1/60).
---@field unscaledDeltaTime any Real seconds since the last frame, whatever the time scale.
---@field timeScale any How fast the simulation runs (1 normal, 0 paused; Time.SetTimeScale).
---@field realTime any Real seconds since Play began (high resolution, never scaled).
---@field SetTimeScale function SetTimeScale(scale): Slows, speeds up (up to 100) or pauses (0) scripts' dt, timers, physics and animation; from the next frame.
---@field OnUpdate function OnUpdate(function(dt) ... end): Runs the function every frame after every script's Update (owned by this script).

---@class Timer
---@field After function After(seconds, function(...) ... end, ...): Runs the function once, seconds of game time from now (0: next frame), with the extra values.
---@field Every function Every(seconds, function(...) ... end, ...): Runs the function every seconds of game time (at most once per frame), with the extra values.

---@class TimerHandle
---@field Active any Whether the timer will still run (read-only).
---@field Remaining any Seconds until it next runs (0 once it has ended; read-only).
---@field Paused any Whether it is paused (read-only).
---@field Cancel function Cancel(): Stops the timer (doing it again does nothing).
---@field Pause function Pause(): Holds the timer where it is.
---@field Resume function Resume(): Lets a paused timer run on.
---@field Restart function Restart(): A full delay or interval from now; false when the timer has ended.

---@class Transform
---@field Position Vector3 World position (centre of a primitive, origin of a model).
---@field Rotation Vector3 Rotation in degrees around x, y and z.
---@field Scale Vector3 Size of a primitive, scale of a model (minimum enforced).

---@class Tween
---@field Create fun(element: GuiElement, info: TweenInfo, goals: table): TweenHandle A tween of an element's properties to the goal values (not playing yet: call Play). Goals are property names and their end values: numbers, Colors, Vector2s, Dim2s (Position, Size), e.g. { Position = Dim2.new(0.5, 0, 0.5, 0), BackgroundColor = Color.fromHex("#3478F6"), Alpha = 0 }. A tween is the creating script's: it stops when the script does.

---@class TweenHandle
---@field Element GuiElement The element it moves.
---@field State string "Created", "Playing", "Paused", "Completed" or "Cancelled".
---@field Cancel fun(self: TweenHandle) Stops it for good where it is (OnCompleted does not fire).
---@field OnCompleted fun(self: TweenHandle, callback: fun()): Connection Runs when it reaches its end (after its repeats).
---@field Pause fun(self: TweenHandle) Stops it where it is; Play resumes.
---@field Play fun(self: TweenHandle) Starts (or resumes) it. Playing again after it completed starts over from the element's values now.

---@class UI
---@field Find function Find(name): The first GUI element with this name (tree order), or nil.
---@field FindAll function FindAll(name): Every GUI element with this name, as a list (empty when none).
---@field FindPath function FindPath(path): The element at a path of names from the Canvas ("HUD/Menu/Play"), or nil.
---@field FindById function FindById(id): The GUI element with this Id, or nil.
---@field Create function Create(type, name? | options?, parent?): A new element of a type UI.GetTypes() lists ("Frame", "Text", "Button", "Image", "TextBox", "ScrollFrame", "Toggle", "Slider", "ProgressBar", "Dropdown"; gone at Stop). Options: Name, Parent, Position, Size, Anchor, Text, TextColor, Color, FontSize, Visible, ZOrder, Opacity, Image, Enabled, HorizontalAlignment, VerticalAlignment, PlaceholderText, MaxLength, ClearOnSubmit, and any other settable property of the type.
---@field MeasureText function MeasureText(text, fontSize?): Returns the text's width and one line's height in pixels in the game GUI's font (for wrapping and fitting).
---@field Root GuiRoot The Canvas every top-level element is inside.
---@field GetCanvasRect function GetCanvasRect(): Returns the game view's x, y, width, height in window pixels (to place GUI at a Camera.WorldToScreen point).
---@field GetHovered fun(): GuiElement? The topmost element that takes the pointer under it (nil when none).
---@field GetNavigationEnabled fun(): boolean Whether keyboard and controller navigation is on.
---@field GetSelected fun(): GuiElement? The element navigation is on (nil when none).
---@field GetTypes fun(): string[] The element types UI.Create makes, in order.
---@field IsPointerOverGui fun(): boolean Whether the pointer is on the GUI this frame (over an element that takes it, holding one, or anywhere while a Modal shows): the game's mouse buttons and wheel are blocked then.
---@field SetNavigationEnabled fun(enabled: boolean) Turns keyboard and controller navigation on or off: Tab / Shift+Tab, the arrow keys and the D-pad move between controls, Enter, Space or A presses, B steps back; Left / Right change a selected Slider. Off by default; while it is on, the keys it uses do not reach scripts that frame.
---@field SetSelected fun(element?: GuiElement?): boolean Moves navigation to an element (nil: none). False when it cannot be selected (hidden, disabled, not a control and not Selectable, outside the open Modal).

---@class Vector2
---@field down Vector2 (0, -1).
---@field left Vector2 (-1, 0).
---@field one Vector2 (1, 1).
---@field right Vector2 (1, 0).
---@field up Vector2 (0, 1).
---@field zero Vector2 (0, 0), a new value each time.
---@field add fun(a: Vector2, b: Vector2): Vector2 a + b.
---@field angle fun(a: Vector2, b: Vector2): number Degrees from a to b, -180 to 180 (counter-clockwise positive).
---@field clampMagnitude fun(v: Vector2, maxLength: number): Vector2 v shortened to at most maxLength.
---@field cross fun(a: Vector2, b: Vector2): number The z of the 3D cross product: positive when b is counter-clockwise from a.
---@field distance fun(a: Vector2, b: Vector2): number The distance between two points.
---@field dot fun(a: Vector2, b: Vector2): number The dot product.
---@field fromAngle fun(degrees: number): Vector2 The unit vector at this angle (degrees, 0 = (1, 0)).
---@field lerp fun(a: Vector2, b: Vector2, t: number): Vector2 a + (b - a) * t (t is not clamped).
---@field magnitude fun(v: Vector2): number Its length.
---@field max fun(a: Vector2, b: Vector2): Vector2 The larger of each component.
---@field min fun(a: Vector2, b: Vector2): Vector2 The smaller of each component.
---@field moveTowards fun(current: Vector2, target: Vector2, maxDelta: number): Vector2 current moved towards target by at most maxDelta.
---@field mul fun(v: Vector2, scale: number): Vector2 v times a number.
---@field new fun(x?: number, y?: number): Vector2 A new vector; no arguments for (0, 0).
---@field normalize fun(v: Vector2): Vector2 The same direction with length 1 ((0, 0) stays (0, 0)).
---@field perpendicular fun(v: Vector2): Vector2 v turned 90 degrees counter-clockwise: (-y, x).
---@field reflect fun(v: Vector2, normal: Vector2): Vector2 v mirrored off a surface with this normal (length 1).
---@field rotate fun(v: Vector2, degrees: number): Vector2 v turned by degrees (counter-clockwise).
---@field sqrMagnitude fun(v: Vector2): number Its length squared (cheaper; for comparisons).
---@field sub fun(a: Vector2, b: Vector2): Vector2 a - b.

---@class Vector3
---@field x any X component (read-write).
---@field y any Y component (read-write).
---@field z any Z component (read-write).

---@class Vector3Library
---@field new function new(x, y, z): A vector value (no arguments: 0, 0, 0); +, -, * and / work on vectors.
---@field add function add(a, b): a + b.
---@field sub function sub(a, b): a - b.
---@field mul function mul(v, n): v scaled by the number n.
---@field dot function dot(a, b): The dot product.
---@field cross function cross(a, b): The cross product.
---@field magnitude function magnitude(v): The length.
---@field normalize function normalize(v): Length 1 in the same direction (zero stays zero).
---@field distance function distance(a, b): The distance between two points.
---@field lerp function lerp(a, b, t): a + (b - a) * t.
---@field clampMagnitude function clampMagnitude(v, maxLength): The same direction, at most maxLength long (a speed limit).
---@field moveTowards function moveTowards(a, b, maxDelta): From a toward b by at most maxDelta, never past b (steady acceleration).
---@field project function project(v, onto): The part of v along onto.
---@field angle function angle(a, b): The angle between two vectors in degrees (0 to 180).

---@class Vector4
---@field one Vector4 (1, 1, 1, 1).
---@field zero Vector4 (0, 0, 0, 0).
---@field distance fun(a: Vector4, b: Vector4): number The distance between two points.
---@field dot fun(a: Vector4, b: Vector4): number The dot product.
---@field lerp fun(a: Vector4, b: Vector4, t: number): Vector4 a + (b - a) * t.
---@field magnitude fun(v: Vector4): number Its length.
---@field new fun(x?: number, y?: number, z?: number, w?: number): Vector4 A new vector; no arguments for (0, 0, 0, 0).
---@field normalize fun(v: Vector4): Vector4 The same direction with length 1.

---@class coroutine
---@field close function close(co): Closes a suspended or dead coroutine.
---@field create function create(f): A new coroutine running f.
---@field isyieldable function isyieldable(co?): Whether the coroutine can yield.
---@field resume function resume(co, ...): Starts or continues co; returns true and its values, or false and an error.
---@field running function running(): The running coroutine, and whether it is the main one.
---@field status function status(co): "suspended", "running", "normal" or "dead".
---@field wrap function wrap(f): A function that resumes a new coroutine running f.
---@field yield function yield(...): Pauses the running coroutine, handing values to resume.

---@class debug
---@field traceback function traceback(message?, level?): The message followed by the call stack (e.g. for xpcall).

---@class math
---@field abs function abs(x): Absolute value.
---@field acos function acos(x): Arc cosine (radians).
---@field asin function asin(x): Arc sine (radians).
---@field atan function atan(y, x?): Arc tangent (radians).
---@field ceil function ceil(x): Smallest integer >= x.
---@field clamp function clamp(x, min, max): x kept within min..max (Wisko helper).
---@field cos function cos(x): Cosine of x (radians).
---@field deg function deg(x): Radians to degrees.
---@field exp function exp(x): e to the power x.
---@field floor function floor(x): Largest integer <= x.
---@field fmod function fmod(x, y): Remainder of x / y (towards zero).
---@field huge any Infinity.
---@field lerp function lerp(a, b, t): a + (b - a) * t (Wisko helper).
---@field log function log(x, base?): Logarithm (natural by default).
---@field max function max(x, ...): Largest argument.
---@field maxinteger any Largest integer.
---@field min function min(x, ...): Smallest argument.
---@field mininteger any Smallest integer.
---@field modf function modf(x): Integral and fractional parts.
---@field pi any The value of pi.
---@field rad function rad(x): Degrees to radians.
---@field random function random(m?, n?): Random number: [0,1), [1,m] or [m,n].
---@field randomseed function randomseed(x?, y?): Seeds math.random (one generator for every script in the game).
---@field round function round(x): The nearest whole number, halves away from zero (Wisko helper).
---@field sign function sign(x): -1, 0 or 1 (Wisko helper).
---@field sin function sin(x): Sine of x (radians).
---@field sqrt function sqrt(x): Square root.
---@field tan function tan(x): Tangent of x (radians).
---@field tointeger function tointeger(x): x as an integer, or nil.
---@field type function type(x): "integer", "float" or nil.
---@field ult function ult(m, n): Unsigned integer comparison m < n.
---@field approximately fun(a: number, b: number, epsilon?: number): boolean Whether a and b are equal within epsilon (relative to their size; default 1e-6).
---@field deltaAngle fun(current: number, target: number): number The shortest difference between two angles in degrees (-180 to 180).
---@field inverseLerp fun(a: number, b: number, value: number): number Where value is between a and b, as a fraction (0 at a, 1 at b; not clamped).
---@field isFinite fun(x: any): boolean Whether x is a number that is neither NaN nor infinite.
---@field isNaN fun(x: any): boolean Whether x is NaN.
---@field lerpAngle fun(a: number, b: number, t: number): number Interpolates angles in degrees the short way around.
---@field moveTowards fun(current: number, target: number, maxDelta: number): number current moved towards target by at most maxDelta.
---@field pingPong fun(t: number, length: number): number t bounced back and forth between 0 and length.
---@field remap fun(value: number, fromMin: number, fromMax: number, toMin: number, toMax: number): number value moved from the range fromMin..fromMax to toMin..toMax (not clamped).
---@field smoothDamp fun(current: number, target: number, velocity: number, smoothTime: number, deltaTime: number, maxSpeed?: number?): number, number A critically damped spring towards target: the new value and velocity (keep the velocity for the next frame).
---@field smoothstep fun(edge0: number, edge1: number, x: number): number 0 below edge0, 1 above edge1, a smooth S-curve between.
---@field wrap fun(value: number, length: number): number value kept in 0..length by wrapping around (math.wrap(370, 360) is 10).

---@class os
---@field clock function clock(): CPU time used by the game, in seconds.
---@field date function date(format?, time?): A formatted date, or a table with "*t".
---@field difftime function difftime(t2, t1): Seconds between two times.
---@field time function time(t?): The current time (or a date table's) as a number.

---@class package
---@field config any Path separators and marks (standard format).
---@field cpath any Native module path: empty (native modules are not available).
---@field loaded any Modules require has loaded, by name (this script's).
---@field path any Where require looks: "./?.lua;./?/init.lua" ("." is Assets/Scripts).
---@field preload any Loader functions for module names, tried first.
---@field searchers any The functions require uses to find a module.
---@field searchpath function searchpath(name, path, sep?, rep?): The first file for name along path, or nil and the files tried.

---@class string
---@field byte function byte(s, i?, j?): Character codes of s[i..j].
---@field char function char(...): String from character codes.
---@field find function find(s, pattern, init?, plain?): Start and end of the first match, or nil.
---@field format function format(fmt, ...): Formatted string (like C printf).
---@field gmatch function gmatch(s, pattern): Iterator over all matches.
---@field gsub function gsub(s, pattern, repl, n?): Copy with matches replaced; also returns the count.
---@field len function len(s): Length in bytes.
---@field lower function lower(s): Lowercase copy.
---@field match function match(s, pattern, init?): Captures of the first match, or nil.
---@field pack function pack(fmt, ...): Binary-packs values into a string.
---@field packsize function packsize(fmt): Size of a pack format.
---@field rep function rep(s, n, sep?): s repeated n times.
---@field reverse function reverse(s): Reversed copy (bytes).
---@field sub function sub(s, i, j?): Substring s[i..j].
---@field unpack function unpack(fmt, s, pos?): Values packed with string.pack.
---@field upper function upper(s): Uppercase copy.

---@class table
---@field concat function concat(t, sep?, i?, j?): Joins t[i..j] into a string.
---@field insert function insert(t, pos?, value): Inserts a value (at the end by default).
---@field move function move(a1, f, e, t, a2?): Copies a1[f..e] into a2 at t.
---@field pack function pack(...): Table of the arguments with field n.
---@field remove function remove(t, pos?): Removes and returns an element (the last by default).
---@field sort function sort(t, comp?): Sorts t in place.
---@field unpack function unpack(t, i?, j?): Returns t[i..j] as values.

---@class utf8
---@field char function char(...): UTF-8 string from code points.
---@field charpattern any Pattern matching one UTF-8 character.
---@field codepoint function codepoint(s, i?, j?): Code points of s[i..j].
---@field codes function codes(s): Iterator over positions and code points.
---@field len function len(s, i?, j?): Number of UTF-8 characters.
---@field offset function offset(s, n, i?): Byte position of the n-th character.

---Sky, sun, ambient light, fog and image settings (changes last until Stop).
---@type Atmosphere
Atmosphere = nil

---Sound: play the project's WAV files (flat or in the world), buses with volume and effects (Wisko 1.0.0).
---@type Audio
Audio = nil

---The Play view's camera (changes last until Stop).
---@type Camera
Camera = nil

---Named cameras: switching, blends, shake, paths and feeds for GUI images.
---@type Cameras
Cameras = nil

---Colours {r, g, b, a}, each 0 to 1. Anywhere the engine takes a colour it also takes "#RRGGBB", "#RRGGBBAA" or "#RGB". + and * (by a number or per channel) and == work.
---@type Color
Color = nil

---Lines, boxes, spheres and paths drawn while playing, for debugging.
---@type DebugDraw
DebugDraw = nil

---Pictures projected onto surfaces: scratches, marks, impacts (Wisko 1.0.0).
---@type Decals
Decals = nil

---GUI positions and sizes: a fraction of the parent plus pixels on each axis {xScale, xOffset, yScale, yOffset}. + and - and == work.
---@type Dim2
Dim2 = nil

---Easing curves (the ones Tween uses): Linear, Quad/Cubic/Quart/Sine/Expo/Back In, Out and InOut, ElasticIn/Out, BounceIn/Out.
---@type Easing
Easing = nil

---Named messages between scripts, delivered at the start of the next frame.
---@type Events
Events = nil

---The game itself: its name and version, whether it runs as an exported game, fullscreen, and Quit() (in the editor, Quit leaves Play).
---@type Game
Game = nil

---Saves and loads plain Lua data in named slots of the project's Saves folder.
---@type GameSave
GameSave = nil

---The game's clock: days, hours, day length, schedules.
---@type GameTime
GameTime = nil

---Rendering settings: tone mapping, bloom, vignette, ambient occlusion, white balance, shadows, quality (changes last until Stop; Universal renderer).
---@type Graphics
Graphics = nil

---Keyboard and mouse state for this frame (read-only).
---@type Input
Input = nil

---The project's shared materials (Assets/Materials): their names and values; object:SetSharedMaterial uses one.
---@type Materials
Materials = nil

---4x4 transform matrices: 16 numbers m[1]..m[16], row by row, for column vectors (p' = M * p). M * M combines (the right one first); M * v transforms a point.
---@type Matrix4
Matrix4 = nil

---Walkable-area paths, reachability and agents that walk objects along them.
---@type Navigation
Navigation = nil

---Seeded smooth noise (Perlin, fractal) for generation.
---@type Noise
Noise = nil

---Particle emitters (rain, snow, sparks), drawn while playing.
---@type Particles
Particles = nil

---Curves through points (linear, Catmull-Rom, Bezier) and objects that follow them.
---@type PathLibrary
Path = nil

---View cones, line of sight, sensors and developer-defined noises.
---@type Perception
Perception = nil

---Questions about the running physics world (raycasts, sphere casts, overlaps).
---@type Physics
Physics = nil

---Rotations as quaternions {x, y, z, w}. q * q combines two rotations (the right one first); q * v turns a Vector3. Euler angles are degrees in the convention object Rotation uses, so Quaternion.fromEuler(object.Rotation) is the object's orientation.
---@type Quaternion
Quaternion = nil

---Seeded random generators: the same seed, the same numbers on every platform.
---@type RandomLibrary
Random = nil

---The running scene's objects (changes last until Stop).
---@type Scene
Scene = nil

---One plain table every script of this Play session sees (empty at each Play).
---@type any
Shared = nil

---Frame timing (read-only).
---@type Time
Time = nil

---Runs functions later, in game time (this script's timers end with it).
---@type Timer
Timer = nil

---Moves GUI element properties smoothly over time.
---@type Tween
Tween = nil

---The game GUI while playing (changes last until Stop).
---@type UI
UI = nil

---2D vectors (screen positions, sizes, directions): plain tables {x, y} with + - * / and ==. The functions take Vector2 values (any table with numbers x and y works).
---@type Vector2
Vector2 = nil

---Vector values and math (Vector3.new(x, y, z), add, dot, cross, ...).
---@type Vector3Library
Vector3 = nil

---Four-component vectors: plain tables {x, y, z, w} with + - * / and ==.
---@type Vector4
Vector4 = nil

---The scene object this script is attached to.
---@type ScriptObject
self = nil

---Runs once when Play begins.
---function Start()
---Runs every frame while playing; dt = seconds since the last frame.
---function Update(dt)
---Runs every frame after physics has moved everything (follow cameras read final positions here).
---function LateUpdate(dt)
---This object started touching other (nil: the environment, e.g. the baseplate); contact: where and how hard.
---function OnCollisionEnter(other, contact)
---Once per frame while this object keeps touching other (nil: the environment); contact: the latest touch.
---function OnCollisionStay(other, contact)
---This object stopped touching other (it may no longer exist: check other.Exists).
---function OnCollisionExit(other)
---A trigger started overlapping: this object is the trigger or the Part entering it (contact.Normal is nil).
---function OnTriggerEnter(other, contact)
---Once per frame while the trigger overlap lasts.
---function OnTriggerStay(other, contact)
---The trigger overlap ended (other may no longer exist: check other.Exists).
---function OnTriggerExit(other)
---Runs once when this object is destroyed while playing (not at Stop); self no longer exists.
---function OnDestroy()
