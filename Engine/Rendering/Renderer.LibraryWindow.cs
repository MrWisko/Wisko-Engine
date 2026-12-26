using Wisko.Engine.Input;
using Wisko.Engine.Math;
using Wisko.Engine.Text;
using Wisko.Engine.UI;
using Wisko.Engine.Workspaces;

namespace Wisko.Engine.Rendering;

/// <summary>
/// The Workspace Library window (Project ▸ Workspace Library…): the workspace's reusable models,
/// textures, audio, scripts and animations, and its templates, with search, a type filter, texture previews and each
/// file's facts. Add to Project copies the file into the open project through the importer Wisko already uses for its
/// kind, so the project keeps its own copy under a project-relative path and never depends on the workspace. A project
/// file of the same name is never overwritten: the window asks (Keep Both, or Use the Project's File). Folders are read
/// on a background thread. Like Export Game, the window takes the input while it is open (Escape or × closes it).
/// </summary>
public sealed partial class Renderer
{
    private const float LibraryMaxWidth = 760f;
    private const float LibraryMaxHeight = 700f;
    private const float LibraryRow = 58f;
    private const float LibraryHeader = 150f;
    private const float LibraryText = 1.6f;
    private const float LibraryTitle = 2.0f;
    private const float LibrarySmall = 1.4f;

    private static readonly WorkspaceArea[] LibraryTabs =
        [WorkspaceArea.Models, WorkspaceArea.Textures, WorkspaceArea.Audio, WorkspaceArea.Scripts, WorkspaceArea.Animations, WorkspaceArea.Templates];

    private static readonly Vector3 LibraryRowFill = new(0.15f, 0.16f, 0.19f);
    private static readonly Vector3 LibraryRowHover = new(0.18f, 0.19f, 0.23f);
    private static readonly Vector3 LibraryMuted = new(0.60f, 0.63f, 0.69f);
    private static readonly Vector3 LibraryWarning = new(0.95f, 0.75f, 0.35f);

    private IUiRenderer? _libraryUi;
    private IUiImageRenderer? _libraryImages;
    private IUiTextureCache? _libraryPreviews;
    private bool _libraryOpen;
    private WorkspaceArea _libraryArea = WorkspaceArea.Textures;
    private string _librarySearch = string.Empty;
    private string? _libraryExtension;
    private float _libraryScroll;
    private Task<List<LibraryAsset>>? _libraryScan;
    private WorkspaceArea _libraryScanArea;
    private List<LibraryAsset> _libraryAssets = [];
    private List<ProjectTemplate> _libraryTemplates = [];
    private string? _libraryProblem;

    /// <summary>The workspace the editor works in (the Hub's), or null.</summary>
    internal Func<WorkspaceFolder?>? WorkspaceQuery { get; set; }

    /// <summary>Imports a model or animation file into the open project the editor's way (a copy, placed in the world).</summary>
    internal Action<string>? LibraryModelRequested { get; set; }

    /// <summary>Project ▸ Back Up Project (the host makes the backup in the background).</summary>
    internal Action? BackUpRequested { get; set; }

    /// <summary>Project ▸ Workspace Settings… (the host leaves to the Hub's Workspace page).</summary>
    internal Action? WorkspaceSettingsRequested { get; set; }

    internal bool IsLibraryWindowOpen => _libraryOpen;

    internal WorkspaceArea LibraryArea => _libraryArea;

    /// <summary>The files the window lists now (after search and filter), for checks.</summary>
    internal IReadOnlyList<LibraryAsset> LibraryShown => LibraryFiltered();

    internal bool LibraryScanning => _libraryScan is { IsCompleted: false };

    private UiBox LibraryWindowRect
    {
        get
        {
            var width = MathF.Min(LibraryMaxWidth, MathF.Max(360f, _width - 40f));
            var top = ToolbarRenderer.ToolbarHeight + 8f;
            var height = MathF.Min(LibraryMaxHeight, MathF.Max(260f, _height - top - 16f));
            return new UiBox(MathF.Floor((_width - width) * 0.5f), MathF.Floor(top + MathF.Max(0f, (_height - top - height) * 0.5f)), width, height);
        }
    }

    private UiBox LibraryListRect
    {
        get
        {
            var panel = LibraryWindowRect;
            return new UiBox(panel.X + 12f, panel.Y + LibraryHeader, panel.Width - 24f, MathF.Max(40f, panel.Height - LibraryHeader - 12f));
        }
    }

    /// <summary>Project ▸ Workspace Library…: opens the window (any time but Play; adding needs a saved project).</summary>
    internal void OpenLibraryWindow()
    {
        if (_standalone)
        {
            return;
        }

        if (_playMode.IsPlaying)
        {
            _toast.Show("Stop Play before opening the Workspace Library.");
            return;
        }

        if (WorkspaceQuery?.Invoke() is not { } workspace)
        {
            _toast.Show("No workspace is chosen: see the Hub's Workspace page.", 5f);
            return;
        }

        EndAllEditorDrags();
        _toolbar.CloseMenu();
        _libraryOpen = true;
        Console.WriteLine($"[Library] Opened ({workspace.Root})");
        StartLibraryScan(_libraryArea);
    }

    internal void CloseLibraryWindow()
    {
        if (_libraryOpen)
        {
            _libraryOpen = false;
            Console.WriteLine("[Library] Closed");
        }
    }

    /// <summary>Shows a tab of the window (tests and the tab buttons).</summary>
    internal void ShowLibraryTab(WorkspaceArea area)
    {
        _libraryArea = area;
        _libraryExtension = null;
        _libraryScroll = 0f;
        StartLibraryScan(area);
    }

    internal void SetLibrarySearch(string search)
    {
        _librarySearch = search.Trim();
        _libraryScroll = 0f;
    }

    private void StartLibraryScan(WorkspaceArea area)
    {
        _libraryProblem = null;
        if (WorkspaceQuery?.Invoke() is not { } workspace)
        {
            _libraryProblem = "No workspace is chosen.";
            return;
        }

        if (!workspace.IsAvailable)
        {
            _libraryProblem = $"The workspace folder isn't available now: {workspace.Root}.";
            _libraryAssets = [];
            return;
        }

        if (area == WorkspaceArea.Templates)
        {
            _libraryTemplates = ProjectTemplates.List(workspace.PathOf(WorkspaceArea.Templates), TemplateSource.Workspace)
                .Concat(ProjectTemplates.List(ProjectTemplates.BuiltInFolder(), TemplateSource.BuiltIn)).ToList();
            return;
        }

        _libraryScanArea = area;
        _libraryScan = Task.Run(() => WorkspaceLibrary.Scan(workspace, area));
    }

    private void UpdateLibraryScan()
    {
        if (_libraryScan is not { IsCompleted: true } scan)
        {
            return;
        }

        _libraryScan = null;
        if (_libraryScanArea != _libraryArea)
        {
            StartLibraryScan(_libraryArea);
            return;
        }

        try
        {
            _libraryAssets = scan.GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            _libraryAssets = [];
            _libraryProblem = $"The folder couldn't be read: {ex.Message}";
        }

        _libraryPreviews?.Refresh(_libraryAssets.Where(a => a.Area == WorkspaceArea.Textures && a.Size < 32L << 20).Select(a => a.FullPath).Take(400));
    }

    private List<LibraryAsset> LibraryFiltered() =>
        _libraryArea == WorkspaceArea.Templates ? [] : WorkspaceLibrary.Filter(_libraryAssets, _librarySearch, _libraryExtension);

    // ------------------------------------------------------------------------------------------------- layout

    private UiBox LibraryCloseButton()
    {
        var panel = LibraryWindowRect;
        return new UiBox(panel.X + panel.Width - 34f, panel.Y + 10f, 24f, 24f);
    }

    /// <summary>The tab buttons (checks click them).</summary>
    internal UiBox[] LibraryTabBoxes()
    {
        var panel = LibraryWindowRect;
        var width = (panel.Width - 24f - (LibraryTabs.Length - 1) * 4f) / LibraryTabs.Length;
        return LibraryTabs.Select((_, i) => new UiBox(panel.X + 12f + i * (width + 4f), panel.Y + 46f, width, 26f)).ToArray();
    }

    private UiBox LibrarySearchBox()
    {
        var panel = LibraryWindowRect;
        return new UiBox(panel.X + 12f, panel.Y + 82f, MathF.Min(260f, panel.Width * 0.4f), 26f);
    }

    // The type filter: All and each extension the area takes.
    private IEnumerable<(string? Extension, UiBox Box)> LibraryFilterChips()
    {
        if (_libraryArea == WorkspaceArea.Templates || _libraryUi is null)
        {
            yield break;
        }

        var search = LibrarySearchBox();
        var x = search.X + search.Width + 10f;
        var limit = LibraryWindowRect.X + LibraryWindowRect.Width - 12f - 230f;
        foreach (var extension in new string?[] { null }.Concat(WorkspaceLibrary.ExtensionsOf(_libraryArea)))
        {
            var label = extension ?? "All";
            var width = _libraryUi.MeasureWidth(label, LibrarySmall) + 16f;
            if (x + width > limit)
            {
                yield break;
            }

            yield return (extension, new UiBox(x, search.Y, width, search.Height));
            x += width + 4f;
        }
    }

    private (UiBox OpenFolder, UiBox AddFiles) LibraryHeaderButtons()
    {
        var panel = LibraryWindowRect;
        var search = LibrarySearchBox();
        var right = panel.X + panel.Width - 12f;
        var add = new UiBox(right - 100f, search.Y, 100f, search.Height);
        var open = new UiBox(add.X - 6f - 110f, search.Y, 110f, search.Height);
        return (open, add);
    }

    /// <summary>The Add to Project button of a listed file (checks click it); null when it is scrolled out of view.</summary>
    internal UiBox? LibraryAddButton(int shownIndex)
    {
        var row = LibraryRowRect(shownIndex);
        var list = LibraryListRect;
        if (row.Y < list.Y || row.Y + row.Height > list.Y + list.Height)
        {
            return null;
        }

        return new UiBox(row.X + row.Width - 128f, row.Y + (row.Height - 28f) * 0.5f, 118f, 28f);
    }

    private UiBox LibraryRowRect(int index)
    {
        var list = LibraryListRect;
        return new UiBox(list.X, list.Y + index * (LibraryRow + 4f) - _libraryScroll, list.Width, LibraryRow);
    }

    // ------------------------------------------------------------------------------------------------- input

    private void HandleLibraryWindow(InputManager input)
    {
        UpdateLibraryScan();
        var list = LibraryListRect;
        var count = _libraryArea == WorkspaceArea.Templates ? _libraryTemplates.Count : LibraryFiltered().Count;
        if (input.ScrollDelta != 0f && list.Contains(input.MouseX, input.MouseY))
        {
            var content = count * (LibraryRow + 4f);
            _libraryScroll = global::System.Math.Clamp(_libraryScroll - input.ScrollDelta * 30f, 0f, MathF.Max(0f, content - list.Height));
        }

        if (!input.LeftMousePressed)
        {
            return;
        }

        float x = input.MouseX, y = input.MouseY;
        if (LibraryCloseButton().Contains(x, y))
        {
            CloseLibraryWindow();
            return;
        }

        var tabs = LibraryTabBoxes();
        for (var i = 0; i < tabs.Length; i++)
        {
            if (tabs[i].Contains(x, y))
            {
                ShowLibraryTab(LibraryTabs[i]);
                return;
            }
        }

        if (LibrarySearchBox().Contains(x, y) && _libraryArea != WorkspaceArea.Templates)
        {
            ExportTextRequested?.Invoke(new TextPromptOptions("Search the library", "Words in the file's name or folder; empty shows everything.", "Search", 60,
                Initial: _librarySearch), text =>
            {
                SetLibrarySearch(text);
                return null;
            });
            return;
        }

        foreach (var (extension, box) in LibraryFilterChips())
        {
            if (box.Contains(x, y))
            {
                _libraryExtension = extension;
                _libraryScroll = 0f;
                return;
            }
        }

        var (openFolder, addFiles) = LibraryHeaderButtons();
        if (openFolder.Contains(x, y))
        {
            OpenLibraryFolder();
            return;
        }

        if (addFiles.Contains(x, y) && _libraryArea != WorkspaceArea.Templates)
        {
            AddFilesToLibrary();
            return;
        }

        if (_libraryArea == WorkspaceArea.Templates || !list.Contains(x, y))
        {
            return;
        }

        var shown = LibraryFiltered();
        for (var i = 0; i < shown.Count; i++)
        {
            if (LibraryAddButton(i) is { } add && add.Contains(x, y))
            {
                RequestLibraryAdd(shown[i]);
                return;
            }
        }
    }

    private void OpenLibraryFolder()
    {
        if (WorkspaceQuery?.Invoke() is not { } workspace)
        {
            return;
        }

        var folder = workspace.PathOf(_libraryArea);
        if (!Directory.Exists(folder))
        {
            try
            {
                Directory.CreateDirectory(folder);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _toast.Show($"Couldn't make the folder: {ex.Message}", 5f);
                return;
            }
        }

        if (!Platform.FolderOpener.TryOpen(folder, out var error))
        {
            _toast.Show($"Couldn't open the folder: {error}", 5f);
        }
    }

    // Add Files…: copies files into the library folder (the library keeps its own copies too).
    private void AddFilesToLibrary()
    {
        if (WorkspaceQuery?.Invoke() is not { } workspace)
        {
            return;
        }

        var result = Platform.WorkspacePickers.TryPickLibraryFile(_libraryArea.ToString(), WorkspaceLibrary.ExtensionsOf(_libraryArea), out var path, out var error);
        if (result == Platform.FilePickResult.Failed)
        {
            _toast.Show($"Couldn't open the file picker: {error}", 5f);
        }

        if (result != Platform.FilePickResult.Picked || path is null)
        {
            return;
        }

        var copied = WorkspaceLibrary.TryAddFiles(workspace, _libraryArea, [path], out var problems);
        _toast.Show(problems.Count > 0 ? problems[0] : copied == 0 ? "That file is in the library already." : $"Added {Path.GetFileName(path)} to the library.", 5f);
        StartLibraryScan(_libraryArea);
    }

    private void RequestLibraryAdd(LibraryAsset asset)
    {
        if (ProjectRoot is not { } projectRoot)
        {
            _toast.Show("Save the project first: library files are copied into the project.", 5f);
            return;
        }

        var conflict = WorkspaceLibrary.CheckConflict(asset, projectRoot);
        if (WorkspaceLibrary.IsModelArea(asset.Area))
        {
            if (conflict.Kind == LibraryConflictKind.None)
            {
                LibraryModelRequested?.Invoke(asset.FullPath);
                return;
            }

            _confirm.Open(new ConfirmRequest("Import this model again?",
                $"The project already has a model named \"{Path.GetFileNameWithoutExtension(asset.Name)}\". Importing makes another copy beside it (nothing is overwritten).",
                ["Import a New Copy", "Cancel"], choice =>
                {
                    if (choice == 0)
                    {
                        LibraryModelRequested?.Invoke(asset.FullPath);
                    }
                }, DefaultButton: 1, Width: 520f));
            return;
        }

        switch (conflict.Kind)
        {
            case LibraryConflictKind.Identical:
                _toast.Show($"The project has this file already: {conflict.ExistingPath}.", 5f);
                return;
            case LibraryConflictKind.Different:
                _confirm.Open(new ConfirmRequest($"The project has another \"{Path.GetFileName(conflict.TargetPath)}\"",
                    $"{conflict.ExistingPath} in the project is a different file. Its contents are never replaced.\n\nKeep Both copies the library file under a free name; Use the Project's File keeps the project as it is.",
                    ["Keep Both", "Use the Project's File", "Cancel"], choice =>
                    {
                        if (choice == 0)
                        {
                            AddLibraryAsset(asset, LibraryConflictChoice.KeepBoth);
                        }
                        else if (choice == 1)
                        {
                            _toast.Show($"Kept the project's {conflict.ExistingPath}.", 5f);
                        }
                    }, DefaultButton: 2, Width: 560f));
                return;
            default:
                AddLibraryAsset(asset, LibraryConflictChoice.KeepBoth);
                return;
        }
    }

    private void AddLibraryAsset(LibraryAsset asset, LibraryConflictChoice choice)
    {
        if (ProjectRoot is not { } projectRoot)
        {
            return;
        }

        if (!WorkspaceLibrary.TryAdd(asset, projectRoot, choice, out var projectPath, out var error))
        {
            Console.WriteLine($"[Library] {asset.Relative} not added: {error}");
            _toast.Show($"Not added: {error}", 6f);
            return;
        }

        Console.WriteLine($"[Library] {asset.Area}/{asset.Relative} -> {projectPath}");
        switch (asset.Area)
        {
            case WorkspaceArea.Audio:
                RefreshProjectSounds(force: true);
                _toast.Show($"Added {projectPath}: choose it in the Audio panel.", 5f);
                break;
            case WorkspaceArea.Scripts:
                _toast.Show($"Added {projectPath}: attach it from a part's Scripts.", 5f);
                break;
            default:
                _toast.Show($"Added {projectPath}: choose it as a part's texture.", 5f);
                break;
        }
    }

    // ------------------------------------------------------------------------------------------------- drawing

    private void RenderLibraryWindow(float dpiScale)
    {
        if (!_libraryOpen)
        {
            return;
        }

        _libraryUi ??= UiBackend.CreateRenderer();
        _libraryImages ??= UiBackend.CreateImageRenderer();
        _libraryPreviews ??= UiBackend.CreateTextureCache();
        var ui = _libraryUi;
        var panel = LibraryWindowRect;
        var workspace = WorkspaceQuery?.Invoke();
        ui.BeginBatch(dpiScale);
        ui.DrawRect(0f, 0f, _width, _height, ExportOverlay, 0.45f);
        ui.DrawRect(panel.X - 1f, panel.Y - 1f, panel.Width + 2f, panel.Height + 2f, ExportBorder);
        ui.DrawRect(panel.X, panel.Y, panel.Width, panel.Height, ExportFill);
        ui.DrawString(panel.X + 14f, panel.Y + 12f, "Workspace Library", ExportText, LibraryTitle, FontWeight.SemiBold);
        var close = LibraryCloseButton();
        if (close.Contains(_lastMouseX, _lastMouseY))
        {
            ui.DrawRect(close.X, close.Y, close.Width, close.Height, ExportButtonHover);
        }

        ui.DrawString(close.X + 7f, close.Y + 3f, "×", ExportText, LibraryTitle);

        var tabs = LibraryTabBoxes();
        for (var i = 0; i < tabs.Length; i++)
        {
            var on = LibraryTabs[i] == _libraryArea;
            var box = tabs[i];
            ui.DrawRect(box.X, box.Y, box.Width, box.Height, on ? ExportAccent : box.Contains(_lastMouseX, _lastMouseY) ? ExportButtonHover : ExportButton);
            var label = UiText.Fit(ui, WorkspaceLayout.FolderName(LibraryTabs[i]), box.Width - 6f, LibrarySmall);
            ui.DrawString(box.X + (box.Width - ui.MeasureWidth(label, LibrarySmall)) * 0.5f, box.Y + (box.Height - ui.MeasureLineHeight(LibrarySmall)) * 0.5f,
                label, ExportText, LibrarySmall);
        }

        if (_libraryArea != WorkspaceArea.Templates)
        {
            var search = LibrarySearchBox();
            ui.DrawRect(search.X, search.Y, search.Width, search.Height, new Vector3(0.08f, 0.085f, 0.10f));
            ui.DrawBorderRect(search.X, search.Y, search.Width, search.Height, ExportBorder, 1f);
            var text = _librarySearch.Length > 0 ? _librarySearch : "Search…";
            ui.DrawString(search.X + 8f, search.Y + (search.Height - ui.MeasureLineHeight(LibrarySmall)) * 0.5f, UiText.Fit(ui, text, search.Width - 16f, LibrarySmall),
                _librarySearch.Length > 0 ? ExportText : LibraryMuted, LibrarySmall);
            foreach (var (extension, box) in LibraryFilterChips())
            {
                var on = extension == _libraryExtension;
                ui.DrawRect(box.X, box.Y, box.Width, box.Height, on ? ExportAccent : box.Contains(_lastMouseX, _lastMouseY) ? ExportButtonHover : ExportButton);
                ui.DrawString(box.X + 8f, box.Y + (box.Height - ui.MeasureLineHeight(LibrarySmall)) * 0.5f, extension ?? "All", ExportText, LibrarySmall);
            }
        }

        var (openFolder, addFiles) = LibraryHeaderButtons();
        DrawLibraryButton(ui, openFolder, "Open Folder", true);
        if (_libraryArea != WorkspaceArea.Templates)
        {
            DrawLibraryButton(ui, addFiles, "Add Files…", true);
        }

        var shown = LibraryFiltered();
        var folder = workspace?.PathOf(_libraryArea) ?? string.Empty;
        var info = _libraryProblem
            ?? (LibraryScanning ? "Reading the folder…"
                : _libraryArea == WorkspaceArea.Templates
                    ? "Start a project from a template in the Hub: New World ▸ More Templates. Save your own with a project card's Save as Template…."
                    : $"{shown.Count} of {_libraryAssets.Count} file{(_libraryAssets.Count == 1 ? string.Empty : "s")} in {folder}. Add to Project copies a file into this project; the project never depends on the workspace.");
        ui.DrawString(panel.X + 14f, panel.Y + 118f, UiText.Fit(ui, info, panel.Width - 28f, LibrarySmall), _libraryProblem is null ? LibraryMuted : LibraryWarning, LibrarySmall);

        var list = LibraryListRect;
        ui.SetClip(new UiClip(list.X, list.Y, list.Width, list.Height));
        var previews = new List<(string Path, UiBox Box)>();
        if (_libraryArea == WorkspaceArea.Templates)
        {
            for (var i = 0; i < _libraryTemplates.Count; i++)
            {
                var row = LibraryRowRect(i);
                if (row.Y + row.Height < list.Y || row.Y > list.Y + list.Height)
                {
                    continue;
                }

                var template = _libraryTemplates[i];
                ui.DrawRect(row.X, row.Y, row.Width, row.Height, LibraryRowFill);
                ui.DrawString(row.X + 12f, row.Y + 8f, UiText.Fit(ui, $"{template.Name} · {(template.Source == TemplateSource.BuiltIn ? "built-in" : "yours")}", row.Width - 24f,
                    LibraryText, FontWeight.SemiBold), ExportText, LibraryText, FontWeight.SemiBold);
                ui.DrawString(row.X + 12f, row.Y + 32f, UiText.Fit(ui, template.Description, row.Width - 24f, LibrarySmall), LibraryMuted, LibrarySmall);
            }
        }
        else
        {
            for (var i = 0; i < shown.Count; i++)
            {
                var row = LibraryRowRect(i);
                if (row.Y + row.Height < list.Y || row.Y > list.Y + list.Height)
                {
                    continue;
                }

                var asset = shown[i];
                ui.DrawRect(row.X, row.Y, row.Width, row.Height, row.Contains(_lastMouseX, _lastMouseY) ? LibraryRowHover : LibraryRowFill);
                var preview = new UiBox(row.X + 6f, row.Y + 5f, row.Height - 10f, row.Height - 10f);
                ui.DrawRect(preview.X, preview.Y, preview.Width, preview.Height, ExportButtonOff);
                if (asset.Area == WorkspaceArea.Textures && _libraryPreviews.TryGet(asset.FullPath, out _))
                {
                    previews.Add((asset.FullPath, preview));
                }
                else
                {
                    var kind = asset.Extension.TrimStart('.').ToUpperInvariant();
                    ui.DrawString(preview.X + (preview.Width - ui.MeasureWidth(kind, LibrarySmall)) * 0.5f, preview.Y + (preview.Height - ui.MeasureLineHeight(LibrarySmall)) * 0.5f,
                        kind, LibraryMuted, LibrarySmall);
                }

                var textX = preview.X + preview.Width + 10f;
                var textWidth = row.Width - (textX - row.X) - 140f;
                var folderOf = Path.GetDirectoryName(asset.Relative);
                ui.DrawString(textX, row.Y + 8f, UiText.Fit(ui, string.IsNullOrEmpty(folderOf) ? asset.Name : $"{asset.Name}  ({folderOf})", textWidth, LibraryText, FontWeight.SemiBold),
                    ExportText, LibraryText, FontWeight.SemiBold);
                var facts = string.Join(" · ", WorkspaceLibrary.Describe(asset));
                ui.DrawString(textX, row.Y + 32f, UiText.Fit(ui, facts, textWidth, LibrarySmall), LibraryMuted, LibrarySmall);
                if (LibraryAddButton(i) is { } add)
                {
                    DrawLibraryButton(ui, add, WorkspaceLibrary.IsModelArea(asset.Area) ? "Import to Project" : "Add to Project", ProjectRoot is not null, primary: true);
                }
            }
        }

        ui.SetClip(null);
        ui.Flush(_width, _height);
        var clip = new UiClip(list.X, list.Y, list.Width, list.Height);
        foreach (var (path, box) in previews)
        {
            if (_libraryPreviews.TryGet(path, out var texture))
            {
                UiImages.DrawClipped(_libraryImages, texture, box.X, box.Y, box.Width, box.Height, clip, _width, _height);
            }
        }
    }

    private void DrawLibraryButton(IUiRenderer ui, UiBox box, string label, bool enabled, bool primary = false)
    {
        var over = enabled && box.Contains(_lastMouseX, _lastMouseY);
        ui.DrawRect(box.X, box.Y, box.Width, box.Height, !enabled ? ExportButtonOff : primary ? (over ? ExportAccentHover : ExportAccent) : over ? ExportButtonHover : ExportButton);
        var text = UiText.Fit(ui, label, box.Width - 8f, LibrarySmall);
        ui.DrawString(box.X + (box.Width - ui.MeasureWidth(text, LibrarySmall)) * 0.5f, box.Y + (box.Height - ui.MeasureLineHeight(LibrarySmall)) * 0.5f, text,
            enabled ? ExportText : ExportTextOff, LibrarySmall);
    }

    private void ShutdownLibraryWindow()
    {
        _libraryUi?.Dispose();
        _libraryImages?.Dispose();
        _libraryPreviews?.Dispose();
    }
}
