-- Wisko.UI: ready-made interface pieces (themed panels, buttons, labels, lists, tabs, dialogs, toasts) built on the GUI
-- API that every script has (UI.Create, element properties, Tween, Timer).
--
--   local Kit = require("Wisko.UI")
--   local panel = Kit.Panel({ Size = { 0, 320, 0, 200 }, Anchor = { 0.5, 0.5 }, Position = { 0.5, 0, 0.5, 0 } })
--   Kit.Label(panel, "Settings")
--   Kit.Button(panel, "Close", function() panel:Destroy() end)
--   Kit.Dialog({ Title = "Quit?", Text = "Progress is saved.", Buttons = { "Stay", "Quit" } }, function(choice) print(choice) end)
--
-- Every function makes ordinary elements: change any of their properties afterwards. Colours come from the current theme
-- (Kit.SetTheme("Light"), or a table of your own). This is ordinary Lua on Wisko's public API: copy it to
-- Assets/Scripts/Wisko/UI.lua to change it.

local Kit = {}

Kit.Themes = {
  Dark = {
    Background = "#1E2026", Surface = "#2A2D35", Raised = "#353945", Accent = "#3478F6", Danger = "#E5484D",
    Text = "#FFFFFF", Muted = "#A0A6B4", Radius = 8, Spacing = 8, Padding = 12, FontSize = 18, TitleSize = 24,
  },
  Light = {
    Background = "#F3F4F7", Surface = "#FFFFFF", Raised = "#E6E8EE", Accent = "#2563EB", Danger = "#DC2626",
    Text = "#16181D", Muted = "#5B6170", Radius = 8, Spacing = 8, Padding = 12, FontSize = 18, TitleSize = 24,
  },
}

local theme = Kit.Themes.Dark

-- The theme new pieces use: a name from Kit.Themes or a table with the same keys (missing keys come from Dark).
function Kit.SetTheme(value)
  if type(value) == "string" then
    local found = Kit.Themes[value]
    if found == nil then
      error("Kit.SetTheme: unknown theme \"" .. value .. "\"", 2)
    end
    theme = found
  elseif type(value) == "table" then
    theme = setmetatable(value, { __index = Kit.Themes.Dark })
  else
    error("Kit.SetTheme expects a theme name or a table", 2)
  end
end

function Kit.GetTheme()
  return theme
end

local function color(hex)
  return Color.fromHex(hex)
end
Kit.Color = color

local function merge(defaults, options)
  local result = {}
  for key, value in next, defaults do
    result[key] = value
  end
  if options ~= nil then
    if type(options) ~= "table" then
      error("options must be a table", 3)
    end
    for key, value in next, options do
      result[key] = value
    end
  end
  return result
end

-- A rounded, padded Frame with a soft shadow that stacks its children vertically.
function Kit.Panel(options, parent)
  local panel = UI.Create("Frame", merge({
    Parent = parent, Size = { 0, 320, 0, 240 }, Color = theme.Surface, CornerRadius = theme.Radius,
    ShadowSize = 12, ShadowOffset = Vector2.new(0, 4), Layout = "Vertical", LayoutSpacing = theme.Spacing,
    PaddingLeft = theme.Padding, PaddingTop = theme.Padding, PaddingRight = theme.Padding, PaddingBottom = theme.Padding,
  }, options))
  return panel
end

-- A line of text sized to fit it.
function Kit.Label(parent, text, options)
  return UI.Create("Text", merge({
    Parent = parent, Text = text or "", TextColor = theme.Text, FontSize = theme.FontSize, AutoSize = "Both",
  }, options))
end

-- A themed button; onClick(button) runs when it is clicked.
function Kit.Button(parent, text, onClick, options)
  local button = UI.Create("Button", merge({
    Parent = parent, Text = text or "Button", Size = { 0, 160, 0, 40 }, Color = theme.Accent, TextColor = "#FFFFFF",
    FontSize = theme.FontSize, CornerRadius = theme.Radius, FontWeight = "SemiBold",
  }, options))
  if onClick ~= nil then
    button:OnClick(function() onClick(button) end)
  end
  return button
end

-- A vertical scrolling list: one row per item, made by makeRow(list, item, index) (default: a label with tostring(item)).
-- Returns the ScrollFrame; Kit.SetItems(list, items) fills it again.
function Kit.List(parent, items, makeRow, options)
  local list = UI.Create("ScrollFrame", merge({
    Parent = parent, Size = { 1, 0, 0, 200 }, BackgroundColor = color(theme.Background), CornerRadius = theme.Radius,
    Layout = "Vertical", LayoutSpacing = 4, AutomaticCanvasSize = true, CanvasSize = { 1, 0, 0, 0 },
    PaddingLeft = 6, PaddingTop = 6, PaddingRight = 6, PaddingBottom = 6,
  }, options))
  Kit.SetItems(list, items or {}, makeRow)
  return list
end

function Kit.SetItems(list, items, makeRow)
  for _, child in ipairs(list:GetChildren()) do
    child:Destroy()
  end
  for index, item in ipairs(items) do
    if makeRow ~= nil then
      makeRow(list, item, index)
    else
      Kit.Label(list, tostring(item), { LayoutOrder = index })
    end
  end
end

-- A row of tab buttons over pages. pages: a list of names. onSelect(name, index) runs when a tab is chosen (also for
-- the first one). Returns a table: Bar, Pages (name -> Frame to fill), Select(name).
function Kit.Tabs(parent, pages, onSelect, options)
  local root = UI.Create("Frame", merge({ Parent = parent, Size = { 1, 0, 0, 240 }, Color = theme.Surface, Opacity = 0 }, options))
  local bar = UI.Create("Frame", { Parent = root, Size = { 1, 0, 0, 40 }, Opacity = 0, Layout = "Horizontal", LayoutSpacing = 4 })
  local tabs = { Bar = bar, Pages = {}, Buttons = {} }
  function tabs.Select(name)
    for index, page in ipairs(pages) do
      local chosen = page == name
      tabs.Pages[page].Visible = chosen
      tabs.Buttons[page].Color = chosen and theme.Accent or theme.Raised
      if chosen and onSelect ~= nil then
        onSelect(page, index)
      end
    end
    tabs.Selected = name
  end
  for index, page in ipairs(pages) do
    tabs.Buttons[page] = Kit.Button(bar, page, function() tabs.Select(page) end,
      { Size = { 0, 120, 1, 0 }, LayoutOrder = index, Color = theme.Raised })
    tabs.Pages[page] = UI.Create("Frame", { Parent = root, Position = { 0, 0, 0, 44 }, Size = { 1, 0, 1, -44 }, Opacity = 0, Visible = false })
  end
  if pages[1] ~= nil then
    tabs.Select(pages[1])
  end
  return tabs
end

-- A modal dialog in the middle of the screen: nothing else of the GUI can be clicked while it shows, and the game does
-- not get the mouse. options: Title, Text, Buttons (names, default { "OK" }), Name (the shade's, default "Dialog").
-- onChoose(name) runs once, after it closes.
-- Returns the dialog Frame and a close() function.
function Kit.Dialog(options, onChoose)
  options = options or {}
  local shade = UI.Create("Frame", { Name = options.Name or "Dialog", Size = { 1, 0, 1, 0 }, Color = "#000000", Opacity = 0.45, Modal = true, ZOrder = 1000 })
  local box = Kit.Panel({ Size = { 0, 380, 0, 0 }, AutoSize = "Height", Anchor = { 0.5, 0.5 }, Position = { 0.5, 0, 0.5, 0 },
    Color = theme.Surface }, shade)
  Kit.Label(box, options.Title or "", { FontSize = theme.TitleSize, FontWeight = "SemiBold", LayoutOrder = 1 })
  if options.Text ~= nil then
    Kit.Label(box, options.Text, { TextColor = theme.Muted, AutoSize = "Height", Size = { 1, 0, 0, 20 }, TextWrapped = true, LayoutOrder = 2 })
  end
  local row = UI.Create("Frame", { Parent = box, Size = { 1, 0, 0, 40 }, Opacity = 0, Layout = "Horizontal", LayoutJustify = "End",
    LayoutSpacing = 8, LayoutOrder = 3 })
  local closed = false
  local function close(choice)
    if closed then
      return
    end
    closed = true
    shade:Destroy()
    if onChoose ~= nil and choice ~= nil then
      onChoose(choice)
    end
  end
  local buttons = options.Buttons or { "OK" }
  for index, name in ipairs(buttons) do
    Kit.Button(row, name, function() close(name) end, { Size = { 0, 110, 1, 0 }, LayoutOrder = index,
      Color = index == #buttons and theme.Accent or theme.Raised })
  end
  return box, function() close(nil) end
end

-- A short message at the bottom of the screen that fades out after `seconds` (default 2.5).
function Kit.Toast(text, seconds)
  local toast = UI.Create("Frame", { Name = "Toast", AutoSize = "Both", Anchor = { 0.5, 1 }, Position = { 0.5, 0, 1, -40 },
    Color = theme.Raised, CornerRadius = theme.Radius, PaddingLeft = 14, PaddingRight = 14, PaddingTop = 8, PaddingBottom = 8, ZOrder = 900 })
  Kit.Label(toast, tostring(text))
  Timer.After(seconds or 2.5, function()
    local fade = Tween.Create(toast, { Time = 0.3, Easing = "QuadIn" }, { Alpha = 0 })
    fade:OnCompleted(function() toast:Destroy() end)
    fade:Play()
  end)
  return toast
end

-- Fades an element's Alpha to `to` over `time` seconds (default 0.2); returns the tween.
function Kit.Fade(element, to, time)
  local tween = Tween.Create(element, { Time = time or 0.2, Easing = "QuadOut" }, { Alpha = to })
  tween:Play()
  return tween
end

return Kit
