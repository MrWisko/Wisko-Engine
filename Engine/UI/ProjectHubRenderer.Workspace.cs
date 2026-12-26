using System.Globalization;
using Wisko.Engine.Math;
using Wisko.Engine.Projects;
using Wisko.Engine.Text;
using Wisko.Engine.Workspaces;

namespace Wisko.Engine.UI;

/// <summary>
/// The workspace in the Project Hub: the Workspace page (its folders, sizes, backups and settings), the setup page (the
/// first launch and Change Workspace), the template list (New World ▸ More Templates), the card menu's project
/// operations, registered projects that can't be reached now, the name prompt and the panel of a running job.
/// Everything here only shows and asks; <see cref="ProjectHubController"/> does the work.
/// </summary>
internal sealed partial class ProjectHubRenderer
{
    private const float ButtonRowHeight = 30f;
    private const float AreaRowHeight = 30f;
    private const float SetupOptionHeight = 54f;
    private const float SetupOptionGap = 6f;
    private const float TemplateRowHeight = 54f;
    private const float TemplateHeaderHeight = 30f;

    private static readonly Vector3 Warning = new(0.95f, 0.75f, 0.35f);
    private static readonly Vector3 Selected = new(0.16f, 0.22f, 0.32f);
    private static readonly Vector3 ProgressTrack = new(0.20f, 0.21f, 0.24f);

    private readonly TextPrompt _prompt = new();
    private PromptPurpose _promptPurpose;
    private ProjectInfo? _promptProject;
    private ProjectTemplate? _promptTemplate;

    private IReadOnlyList<ProjectTemplate> _templates = [];
    private float _templateScroll;
    private IReadOnlySet<string> _externalIds = new HashSet<string>(StringComparer.Ordinal);
    private IReadOnlyList<ExternalProjectEntry> _unavailable = [];
    private ExternalProjectEntry? _menuExternal;
    private HubWorkspaceView? _workspace;
    private HubSetupView? _setup;
    private HubJobView? _job;
    private bool _statusIsNote;

    private enum PromptPurpose
    {
        Rename,
        SaveAsTemplate,
        NewFromTemplate
    }

    private enum MenuAction
    {
        Separator,
        ChooseImage,
        ResetImage,
        Rename,
        Duplicate,
        OpenFolder,
        BackUp,
        Restore,
        SaveAsTemplate,
        RemoveFromHub,
        Delete,
        Locate
    }

    private readonly record struct MenuEntry(string Label, MenuAction Action, bool Enabled = true, bool Destructive = false);

    private readonly record struct HubButton(UiBox Box, string Label, ProjectHubCommand Command, bool Primary = false, WorkspaceArea? Area = null,
        string? Text = null, int? Index = null, bool Enabled = true);

    // ---------------------------------------------------------------------------------------------- the controller's side

    /// <summary>The text the prompt confirmed (a name).</summary>
    internal string? CommandText { get; private set; }

    internal ProjectTemplate? CommandTemplate { get; private set; }

    internal WorkspaceArea? CommandArea { get; private set; }

    internal int? CommandIndex { get; private set; }

    internal ExternalProjectEntry? CommandExternal { get; private set; }

    internal bool IsPromptOpen => _prompt.IsOpen;

    internal bool IsJobShown => _job is not null;

    internal HubSetupView? SetupView => _setup;

    internal HubWorkspaceView? WorkspaceView => _workspace;

    internal IReadOnlyList<ProjectTemplate> TemplateList => _templates;

    internal IReadOnlyList<ExternalProjectEntry> UnavailableProjects => _unavailable;

    private bool MenuOpen => _menuProject is not null || _menuExternal is not null;

    /// <summary>A button of the Workspace or setup page by its label (checks click it); null when the page has none.</summary>
    internal UiBox? PageButton(string label)
    {
        var buttons = _view switch
        {
            ProjectHubView.Workspace => WorkspaceButtons(),
            ProjectHubView.Setup => SetupButtons(),
            _ => []
        };
        return buttons.Where(b => b.Label == label && b.Enabled).Select(b => (UiBox?)b.Box).FirstOrDefault();
    }

    /// <summary>The row of a template on the template list (checks click it); null when it is not in view.</summary>
    internal UiBox? TemplateRow(string name)
    {
        var viewport = TemplateListViewport();
        foreach (var (y, height, _, template) in TemplateRows())
        {
            var rect = new UiBox(viewport.X, viewport.Y + y - _templateScroll, viewport.Width, height);
            if (template?.Name == name && rect.Y >= viewport.Y && rect.Y + rect.Height <= viewport.Y + viewport.Height)
            {
                return rect;
            }
        }

        return null;
    }

    /// <summary>The "..." button of card <paramref name="index"/> (checks click it; a click anywhere on an unavailable card opens its menu).</summary>
    internal UiBox MoreButtonOf(int index) => GetMoreButton(GetCard(index), Metrics());

    /// <summary>The projects on the cards, in card order (the unavailable ones follow them).</summary>
    internal IReadOnlyList<ProjectInfo> CardProjects => _projects;

    /// <summary>The hub's own question (Restore, Remove from Hub, Use It Anyway), for checks.</summary>
    internal ConfirmDialog HubConfirm => _confirm;

    internal TextPrompt HubPrompt => _prompt;

    private void ClearCommand()
    {
        CommandText = null;
        CommandTemplate = null;
        CommandArea = null;
        CommandIndex = null;
        CommandExternal = null;
    }

    public void SetTemplates(IReadOnlyList<ProjectTemplate> templates) => _templates = templates;

    public void SetExternal(IReadOnlySet<string> externalIds, IReadOnlyList<ExternalProjectEntry> unavailable)
    {
        _externalIds = externalIds;
        _unavailable = unavailable;
    }

    public void SetWorkspace(HubWorkspaceView view) => _workspace = view;

    public void SetSetup(HubSetupView? view)
    {
        _setup = view;
        if (view is null && _view == ProjectHubView.Setup)
        {
            _view = ProjectHubView.Workspace;
        }
    }

    public void ShowView(ProjectHubView view)
    {
        _view = view;
        _menuProject = null;
        _menuExternal = null;
    }

    public void SetJob(HubJobView? job) => _job = job;

    public void Ask(ConfirmRequest request) => _confirm.Open(request);

    public void SetPromptError(string? error) => _prompt.SetError(error);

    public void ClosePrompt()
    {
        _prompt.Close();
        _promptProject = null;
        _promptTemplate = null;
    }

    private void OpenPrompt(PromptPurpose purpose, TextPromptOptions options, ProjectInfo? project, ProjectTemplate? template)
    {
        _promptPurpose = purpose;
        _promptProject = project;
        _promptTemplate = template;
        _prompt.Open(options);
    }

    private ProjectHubCommand UpdatePrompt(Input.InputManager input, out ProjectInfo? project)
    {
        project = null;
        switch (_prompt.Update(input, _screenWidth, _screenHeight, 1f / 60f))
        {
            case TextPromptResult.Confirmed:
                CommandText = _prompt.Text.Trim();
                CommandTemplate = _promptTemplate;
                project = _promptProject;
                return _promptPurpose switch
                {
                    PromptPurpose.Rename => ProjectHubCommand.Rename,
                    PromptPurpose.SaveAsTemplate => ProjectHubCommand.SaveAsTemplate,
                    _ => ProjectHubCommand.NewFromTemplate
                };
            case TextPromptResult.Cancelled:
                ClosePrompt();
                break;
        }

        return ProjectHubCommand.None;
    }

    // ---------------------------------------------------------------------------------------------- the card menu

    private List<MenuEntry> MenuEntries()
    {
        if (_menuExternal is not null)
        {
            return [new("Locate…", MenuAction.Locate), new(string.Empty, MenuAction.Separator), new("Remove from Hub…", MenuAction.RemoveFromHub)];
        }

        if (_menuProject is not { } project)
        {
            return [];
        }

        var external = _externalIds.Contains(project.Id);
        return
        [
            new("Choose Custom Image…", MenuAction.ChooseImage),
            new("Reset Image", MenuAction.ResetImage, HasCustomThumbnail(project)),
            new(string.Empty, MenuAction.Separator),
            new("Rename…", MenuAction.Rename),
            new("Duplicate", MenuAction.Duplicate),
            new("Open Folder", MenuAction.OpenFolder),
            new(string.Empty, MenuAction.Separator),
            new("Back Up Now", MenuAction.BackUp),
            new("Restore from Backup…", MenuAction.Restore),
            new("Save as Template…", MenuAction.SaveAsTemplate),
            new(string.Empty, MenuAction.Separator),
            external ? new("Remove from Hub…", MenuAction.RemoveFromHub) : new("Delete Project…", MenuAction.Delete, Destructive: true)
        ];
    }

    private static float EntryHeight(MenuEntry entry) => entry.Action == MenuAction.Separator ? MenuSeparatorHeight : MenuItemHeight;

    internal UiBox MenuRect()
    {
        var height = MenuPadding * 2f + MenuEntries().Sum(EntryHeight);
        var x = global::System.Math.Clamp(_menuAnchor.X + _menuAnchor.Width - MenuWidth, 8f, MathF.Max(8f, _screenWidth - MenuWidth - 8f));
        var y = _menuAnchor.Y + _menuAnchor.Height + 4f;
        if (y + height > _screenHeight - 8f)
        {
            y = MathF.Max(8f, _menuAnchor.Y - 4f - height);
        }

        return new UiBox(x, y, MenuWidth, height);
    }

    internal UiBox MenuItemRect(int item)
    {
        var menu = MenuRect();
        var entries = MenuEntries();
        var y = menu.Y + MenuPadding;
        for (var i = 0; i < item && i < entries.Count; i++)
        {
            y += EntryHeight(entries[i]);
        }

        return new UiBox(menu.X + MenuPadding, y, menu.Width - MenuPadding * 2f, item < entries.Count ? EntryHeight(entries[item]) : 0f);
    }

    /// <summary>The menu item with this label (checks); -1 when the open menu has none.</summary>
    internal int MenuIndexOf(string label) => MenuEntries().FindIndex(e => e.Label == label);

    // Any click closes the menu; on an item it also does that item (disabled items do nothing).
    private ProjectHubCommand UpdateMenu(Input.InputManager input, out ProjectInfo? project)
    {
        project = null;
        var entries = MenuEntries();
        var menuProject = _menuProject;
        var menuExternal = _menuExternal;
        if (input.ScrollDelta != 0f)
        {
            _menuProject = null;
            _menuExternal = null;
            return ProjectHubCommand.None;
        }

        if (!input.LeftMousePressed && !input.RightMousePressed)
        {
            return ProjectHubCommand.None;
        }

        var hit = -1;
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].Action != MenuAction.Separator && MenuItemRect(i).Contains(_mouseX, _mouseY))
            {
                hit = i;
            }
        }

        _menuProject = null;
        _menuExternal = null;
        if (!input.LeftMousePressed || hit < 0 || !entries[hit].Enabled)
        {
            return ProjectHubCommand.None;
        }

        project = menuProject;
        switch (entries[hit].Action)
        {
            case MenuAction.ChooseImage:
                return ProjectHubCommand.ChooseCustomThumbnail;
            case MenuAction.ResetImage:
                return ProjectHubCommand.ResetCustomThumbnail;
            case MenuAction.Rename when menuProject is not null:
                OpenPrompt(PromptPurpose.Rename, new TextPromptOptions($"Rename \"{menuProject.Name}\"",
                    _externalIds.Contains(menuProject.Id) ? "Its name in the hub and in the project (its folder keeps its name)." : "The project and its folder get the new name; nothing else changes.",
                    "Rename", ProjectStore.MaxNameLength, Initial: menuProject.Name), menuProject, null);
                return ProjectHubCommand.None;
            case MenuAction.Duplicate:
                return ProjectHubCommand.Duplicate;
            case MenuAction.OpenFolder:
                return ProjectHubCommand.OpenFolder;
            case MenuAction.BackUp:
                return ProjectHubCommand.BackUp;
            case MenuAction.Restore:
                return ProjectHubCommand.Restore;
            case MenuAction.SaveAsTemplate when menuProject is not null:
                OpenPrompt(PromptPurpose.SaveAsTemplate, new TextPromptOptions("Save as template",
                    "In the workspace's Templates folder: the project's files without its saves, editor state or export settings.", "Save",
                    ProjectStore.MaxNameLength, Initial: menuProject.Name), menuProject, null);
                return ProjectHubCommand.None;
            case MenuAction.RemoveFromHub:
                CommandExternal = menuExternal ?? (menuProject is null ? null : new ExternalProjectEntry(menuProject.Id, menuProject.Name, menuProject.FolderPath));
                return ProjectHubCommand.RemoveFromHub;
            case MenuAction.Locate:
                CommandExternal = menuExternal;
                return ProjectHubCommand.Locate;
            case MenuAction.Delete when menuProject is not null:
                AskDelete(menuProject);
                break;
        }

        project = null;
        return ProjectHubCommand.None;
    }

    private void DrawMenu()
    {
        if (!MenuOpen)
        {
            return;
        }

        var menu = MenuRect();
        _screenUi.DrawRect(menu.X - 1f, menu.Y - 1f, menu.Width + 2f, menu.Height + 2f, MenuBorder);
        _screenUi.DrawRect(menu.X, menu.Y, menu.Width, menu.Height, MenuPanel);
        var entries = MenuEntries();
        for (var item = 0; item < entries.Count; item++)
        {
            var entry = entries[item];
            var rect = MenuItemRect(item);
            if (entry.Action == MenuAction.Separator)
            {
                _screenUi.DrawRect(rect.X + 6f, rect.Y + rect.Height * 0.5f, rect.Width - 12f, 1f, MenuBorder);
                continue;
            }

            if (entry.Enabled && rect.Contains(_mouseX, _mouseY))
            {
                _screenUi.DrawRect(rect.X, rect.Y, rect.Width, rect.Height, MenuHover);
            }

            var color = !entry.Enabled ? Muted : entry.Destructive ? DestructiveText : NameText;
            _screenUi.DrawString(rect.X + 10f, rect.Y + (rect.Height - _screenUi.MeasureLineHeight(MetaScale)) * 0.5f, entry.Label, color, MetaScale);
        }
    }

    // ---------------------------------------------------------------------------------------------- registered projects not reachable now

    private ExternalProjectEntry? CardUnavailable(int index) =>
        _view == ProjectHubView.Projects && index >= _projects.Count && index - _projects.Count < _unavailable.Count ? _unavailable[index - _projects.Count] : null;

    private void DrawUnavailableCard(UiBox card, GridMetrics metrics, ExternalProjectEntry entry)
    {
        _screenUi.DrawRect(card.X, card.Y, card.Width, card.Height, IsCardHovered(card) ? Card : CardInactive);
        var thumbnail = GetThumbnailRect(card, metrics);
        _screenUi.DrawRect(thumbnail.X, thumbnail.Y, thumbnail.Width, thumbnail.Height, ThumbnailPlaceholder);
        var iconWidth = MathF.Round(thumbnail.Width * 0.34f);
        var iconHeight = MathF.Round(iconWidth * 0.55f);
        UiIcons.DrawTemplate(_screenUi, WorldTemplate.Classic, thumbnail.X + (thumbnail.Width - iconWidth) * 0.5f, thumbnail.Y + (thumbnail.Height - iconHeight) * 0.5f,
            iconWidth, iconHeight, DeletedBadgeFill);
        var nameScale = metrics.Compact ? CompactNameScale : NameScale;
        var metaScale = metrics.Compact ? CompactMetaScale : MetaScale;
        var nameY = NameY(card, metrics);
        _screenUi.DrawString(card.X + CardPadding + 2f, nameY, Fit(entry.Name, card.Width - CardPadding * 2f - MoreButtonWidth - 8f, nameScale, FontWeight.SemiBold),
            InactiveName, nameScale, FontWeight.SemiBold);
        DrawCardButtons(card, metrics, hovered: false, showTrash: false);
        _screenUi.DrawString(card.X + CardPadding + 2f, MetaY(card, metrics), Fit($"Not available · {entry.Path}", card.Width - CardPadding * 2f - 4f, metaScale), Warning, metaScale);
    }

    private string HomeEmptyText() => _workspace is { Available: false }
        ? "The workspace folder isn't available. See Workspace."
        : "No worlds yet. Create one with New World.";

    // ---------------------------------------------------------------------------------------------- buttons

    private float ButtonWidth(string label) => _screenUi.MeasureWidth(label, MetaScale) + 28f;

    // Right-aligned on a page's heading row; the first named is the rightmost.
    private UiBox HeadingButton(int fromRight, params string[] labels)
    {
        var right = _screenWidth - 40f;
        for (var i = 0; i < fromRight; i++)
        {
            right -= ButtonWidth(labels[i]) + 10f;
        }

        var width = ButtonWidth(labels[fromRight]);
        return new UiBox(right - width, ContentTop, width, ButtonRowHeight + 4f);
    }

    internal UiBox ImportProjectButton() => HeadingButton(1, "Add Existing…", "Import Project…");

    internal UiBox AddExistingButton() => HeadingButton(0, "Add Existing…");

    internal UiBox MoreTemplatesButton() => HeadingButton(0, "More Templates…");

    private void DrawButton(UiBox box, string label, bool primary, bool enabled = true)
    {
        var hovered = enabled && IsHoverable(box);
        var fill = !enabled ? CardInactive : primary ? (hovered ? AccentHover : Accent) : (hovered ? ButtonHover : Card);
        _screenUi.DrawRect(box.X, box.Y, box.Width, box.Height, fill);
        if (!primary)
        {
            _screenUi.DrawBorderRect(box.X, box.Y, box.Width, box.Height, MenuBorder, 1f);
        }

        DrawCentered(box, label, enabled ? (primary ? IconActive : NameText) : Muted, MetaScale, primary ? FontWeight.SemiBold : FontWeight.Regular);
    }

    private void DrawFolderIcon(float cx, float cy, Vector3 color)
    {
        _screenUi.DrawBorderRect(cx - 10f, cy - 5f, 20f, 13f, color, 1.5f);
        _screenUi.DrawRect(cx - 10f, cy - 8f, 8f, 3f, color);
    }

    // ---------------------------------------------------------------------------------------------- pages

    private ProjectHubCommand UpdateWorkspacePages(out ProjectInfo? project)
    {
        project = null;
        if (_view == ProjectHubView.ProjectTemplates)
        {
            return UpdateTemplateList();
        }

        var buttons = _view == ProjectHubView.Setup ? SetupButtons() : WorkspaceButtons();
        foreach (var button in buttons)
        {
            if (button.Enabled && button.Box.Contains(_mouseX, _mouseY))
            {
                CommandArea = button.Area;
                CommandText = button.Text;
                CommandIndex = button.Index;
                return button.Command;
            }
        }

        return ProjectHubCommand.None;
    }

    private void DrawWorkspacePages()
    {
        switch (_view)
        {
            case ProjectHubView.Workspace:
                DrawWorkspacePage();
                break;
            case ProjectHubView.Setup:
                DrawSetupPage();
                break;
            default:
                DrawTemplateList();
                break;
        }
    }

    // ---- Workspace

    private float AreaRowsTop => ContentTop + (_workspace?.Banner is null ? 84f : 112f);

    private List<HubButton> WorkspaceButtons()
    {
        var buttons = new List<HubButton>();
        if (_workspace is not { } view)
        {
            return buttons;
        }

        buttons.Add(new HubButton(HeadingButton(0, "Change Workspace…"), "Change Workspace…", ProjectHubCommand.ChangeWorkspace));
        var left = ContentLeft(_screenWidth);
        var right = _screenWidth - 40f;
        var top = AreaRowsTop;
        for (var i = 0; i < view.Areas.Count; i++)
        {
            var row = view.Areas[i];
            if (row.Exists && view.Available)
            {
                var y = top + i * AreaRowHeight;
                buttons.Add(new HubButton(new UiBox(right - 64f, y + 2f, 64f, AreaRowHeight - 4f), "Open", ProjectHubCommand.OpenArea, Area: row.Area));
            }
        }

        var actions = new List<(string Label, ProjectHubCommand Command, bool Primary, string? Text)>();
        if (!view.Available)
        {
            actions.Add(("Retry", ProjectHubCommand.RetryWorkspace, true, null));
        }
        else
        {
            actions.Add(("Open Workspace Folder", ProjectHubCommand.OpenWorkspaceFolder, false, null));
            if (view.HasMissing)
            {
                actions.Add(("Create Missing Folders", ProjectHubCommand.CreateMissingFolders, true, null));
            }

            actions.Add(("Copy Projects In…", ProjectHubCommand.CopyProjectsIn, false, null));
            if (view.PreviousWorkspace is { } previous)
            {
                actions.Add(($"Copy In from {Path.GetFileName(previous)}…", ProjectHubCommand.CopyProjectsIn, false, previous));
            }

            actions.Add(("Restore a Backup…", ProjectHubCommand.RestoreBackupFile, false, null));
            actions.Add(("Backups Folder…", ProjectHubCommand.ChooseBackupsFolder, false, null));
        }

        var x = left;
        var rowY = top + view.Areas.Count * AreaRowHeight + 46f;
        foreach (var (label, command, primary, text) in actions)
        {
            var width = ButtonWidth(label);
            if (x + width > right && x > left)
            {
                x = left;
                rowY += ButtonRowHeight + 10f;
            }

            buttons.Add(new HubButton(new UiBox(x, rowY, width, ButtonRowHeight), label, command, primary, Text: text));
            x += width + 10f;
        }

        return buttons;
    }

    private void DrawWorkspacePage()
    {
        var left = ContentLeft(_screenWidth);
        var right = _screenWidth - 40f;
        _screenUi.DrawString(left, ContentTop, "Workspace", Heading, HeadingScale, FontWeight.SemiBold);
        if (_workspace is not { } view)
        {
            return;
        }

        var subtitle = view.IsProjectsFolderSession ? $"This session's projects folder (--projects): {view.Root}" : view.Root;
        _screenUi.DrawString(left, ContentTop + 38f, Fit(subtitle, right - left - 220f, SubtitleScale), Muted, SubtitleScale);
        if (view.Banner is { } banner)
        {
            _screenUi.DrawString(left, ContentTop + 66f, Fit(banner, right - left, MetaScale), view.Available ? Warning : Error, MetaScale);
        }

        var top = AreaRowsTop;
        var purposeX = left + 120f;
        var stateX = purposeX + MathF.Min(MathF.Max((right - left - 300f) * 0.55f, 180f), 430f);
        for (var i = 0; i < view.Areas.Count; i++)
        {
            var row = view.Areas[i];
            var y = top + i * AreaRowHeight;
            if (i % 2 == 0)
            {
                _screenUi.DrawRect(left - 8f, y, right - left + 8f, AreaRowHeight, Card, 0.55f);
            }

            var textY = y + (AreaRowHeight - _screenUi.MeasureLineHeight(MetaScale)) * 0.5f;
            _screenUi.DrawString(left, textY, row.Name, NameText, MetaScale, FontWeight.SemiBold);
            _screenUi.DrawString(purposeX, textY, Fit(row.Purpose, stateX - purposeX - 12f, MetaScale), Muted, MetaScale);
            var (state, color) = !view.Available ? ("not available", Error)
                : !row.Exists ? (row.IsCustom ? $"not there yet: {row.Path}" : "missing", Warning)
                : row.IsLink ? ($"a link · {row.Size ?? "…"}", Warning)
                : row.IsCustom ? ($"{row.Path} · {row.Size ?? "…"}", Muted)
                : (row.Size ?? "…", Muted);
            _screenUi.DrawString(stateX, textY, Fit(state, right - 76f - stateX, MetaScale), color, MetaScale);
        }

        var backupsY = top + view.Areas.Count * AreaRowHeight + 12f;
        if (view.BackupsLine.Length > 0)
        {
            _screenUi.DrawString(left, backupsY, Fit(view.BackupsLine, right - left, MetaScale), Muted, MetaScale);
        }

        foreach (var button in WorkspaceButtons())
        {
            DrawButton(button.Box, button.Label, button.Primary, button.Enabled);
        }
    }

    // ---- Setup (first launch, Change Workspace)

    private float SetupOptionsTop => ContentTop + 84f;

    private float SetupWidth => MathF.Min(_screenWidth - 40f - ContentLeft(_screenWidth), 860f);

    private UiBox SetupOptionRect(int index) =>
        new(ContentLeft(_screenWidth), SetupOptionsTop + index * (SetupOptionHeight + SetupOptionGap), SetupWidth, SetupOptionHeight);

    private int VisibleSetupOptions => _setup is null ? 0 : global::System.Math.Min(_setup.Options.Count, 6);

    private float SetupDetailsTop => SetupOptionsTop + VisibleSetupOptions * (SetupOptionHeight + SetupOptionGap) + ButtonRowHeight + 22f;

    private List<string> SetupDetailLines(out List<Vector3> colors)
    {
        var lines = new List<string>();
        colors = [];
        if (_setup?.Check is not { } check)
        {
            return lines;
        }

        lines.Add(check.Kind switch
        {
            WorkspaceLocationKind.NewFolder => "Wisko creates this folder and its standard folders in it.",
            WorkspaceLocationKind.EmptyFolder => "An empty folder: Wisko adds its standard folders.",
            WorkspaceLocationKind.ExistingWorkspace => $"A Wisko workspace with {check.ProjectCount} project{(check.ProjectCount == 1 ? string.Empty : "s")}.",
            WorkspaceLocationKind.ExistingProjects => $"An earlier Wisko folder with {check.ProjectCount} project{(check.ProjectCount == 1 ? string.Empty : "s")}: they stay where they are; Wisko adds the standard folders that are missing.",
            _ => "A folder with other files: Wisko adds its folders beside them and changes nothing else."
        });
        colors.Add(NameText);
        foreach (var error in check.Errors)
        {
            lines.Add(error);
            colors.Add(Error);
        }

        foreach (var warning in check.Warnings)
        {
            lines.Add(warning);
            colors.Add(Warning);
        }

        foreach (var note in check.Notes.Where(n => !lines.Contains(n)))
        {
            lines.Add(note);
            colors.Add(Muted);
        }

        return lines;
    }

    private List<HubButton> SetupButtons()
    {
        var buttons = new List<HubButton>();
        if (_setup is not { } setup)
        {
            return buttons;
        }

        for (var i = 0; i < VisibleSetupOptions; i++)
        {
            buttons.Add(new HubButton(SetupOptionRect(i), setup.Options[i].Title, ProjectHubCommand.SetupSelect, Index: i));
        }

        var left = ContentLeft(_screenWidth);
        var chooseY = SetupOptionsTop + VisibleSetupOptions * (SetupOptionHeight + SetupOptionGap) + 4f;
        buttons.Add(new HubButton(new UiBox(left, chooseY, ButtonWidth("Choose Another Folder…"), ButtonRowHeight), "Choose Another Folder…", ProjectHubCommand.SetupChooseFolder));

        var detailCount = SetupDetailLines(out _).Count;
        var y = MathF.Min(_screenHeight - GridBottomMargin - ButtonRowHeight - 34f, SetupDetailsTop + detailCount * 22f + 18f);
        var usable = setup.Check?.IsUsable == true;
        var label = setup.Check?.Kind is WorkspaceLocationKind.ExistingWorkspace or WorkspaceLocationKind.ExistingProjects ? "Use This Workspace" : "Create Workspace";
        var primary = new UiBox(left, y, ButtonWidth(label) + 20f, ButtonRowHeight + 6f);
        buttons.Add(new HubButton(primary, label, ProjectHubCommand.SetupConfirm, Primary: true, Enabled: usable));
        if (!setup.FirstLaunch)
        {
            buttons.Add(new HubButton(new UiBox(primary.X + primary.Width + 10f, y, ButtonWidth("Cancel"), ButtonRowHeight + 6f), "Cancel", ProjectHubCommand.SetupCancel));
        }

        return buttons;
    }

    private void DrawSetupPage()
    {
        var left = ContentLeft(_screenWidth);
        if (_setup is not { } setup)
        {
            return;
        }

        _screenUi.DrawString(left, ContentTop, setup.FirstLaunch ? "Choose your workspace" : "Change workspace", Heading, HeadingScale, FontWeight.SemiBold);
        _screenUi.DrawString(left, ContentTop + 38f,
            Fit("One folder for your projects, reusable models, textures, audio and scripts, exports, templates and backups.", _screenWidth - left - 40f, SubtitleScale),
            Muted, SubtitleScale);

        for (var i = 0; i < VisibleSetupOptions; i++)
        {
            var option = setup.Options[i];
            var rect = SetupOptionRect(i);
            var chosen = i == setup.Selected;
            _screenUi.DrawRect(rect.X, rect.Y, rect.Width, rect.Height, chosen ? Selected : IsHoverable(rect) ? CardHover : Card);
            if (chosen)
            {
                _screenUi.DrawBorderRect(rect.X, rect.Y, rect.Width, rect.Height, Accent, 2f);
            }

            UiIcons.FillCircle(_screenUi, rect.X + 18f, rect.Y + rect.Height * 0.5f, 7f, chosen ? Accent : MenuBorder);
            if (!chosen)
            {
                UiIcons.FillCircle(_screenUi, rect.X + 18f, rect.Y + rect.Height * 0.5f, 5f, Card);
            }

            var textX = rect.X + 36f;
            var width = rect.Width - 48f;
            var title = $"{option.Title} · {option.Detail}";
            _screenUi.DrawString(textX, rect.Y + 8f, Fit(title, width, MetaScale, FontWeight.SemiBold), NameText, MetaScale, FontWeight.SemiBold);
            _screenUi.DrawString(textX, rect.Y + 30f, Fit(option.Path, width, MetaScale), Muted, MetaScale);
        }

        var lines = SetupDetailLines(out var colors);
        var y = SetupDetailsTop;
        for (var i = 0; i < lines.Count; i++)
        {
            _screenUi.DrawString(left, y + i * 22f, Fit(lines[i], SetupWidth, MetaScale), colors[i], MetaScale);
        }

        var buttons = SetupButtons();
        foreach (var button in buttons)
        {
            if (button.Command != ProjectHubCommand.SetupSelect)
            {
                DrawButton(button.Box, button.Label, button.Primary, button.Enabled);
            }
        }

        var confirm = buttons.FirstOrDefault(b => b.Command == ProjectHubCommand.SetupConfirm);
        _screenUi.DrawString(left, confirm.Box.Y + confirm.Box.Height + 12f,
            Fit("Nothing is moved or deleted. Wisko makes only its standard folders: Projects, Models, Textures, Audio, Scripts, Animations, Exports, Backups and Templates.",
                SetupWidth, MetaScale), Muted, MetaScale);
    }

    // ---- Templates (New World ▸ More Templates)

    private UiBox TemplateListViewport() =>
        new(ContentLeft(_screenWidth), ContentTop + 84f, MathF.Min(_screenWidth - 40f - ContentLeft(_screenWidth), 900f),
            MathF.Max(0f, _screenHeight - GridBottomMargin - (ContentTop + 84f)));

    // The list's rows (category headings and templates) at their unscrolled offsets.
    private List<(float Y, float Height, string? Heading, ProjectTemplate? Template)> TemplateRows()
    {
        var rows = new List<(float, float, string?, ProjectTemplate?)>();
        var y = 0f;
        foreach (var group in _templates.GroupBy(t => t.Category))
        {
            rows.Add((y, TemplateHeaderHeight, group.Key, null));
            y += TemplateHeaderHeight;
            foreach (var template in group)
            {
                rows.Add((y, TemplateRowHeight, null, template));
                y += TemplateRowHeight + 6f;
            }

            y += 8f;
        }

        return rows;
    }

    private void ScrollTemplates(float delta)
    {
        var rows = TemplateRows();
        var height = rows.Count == 0 ? 0f : rows[^1].Y + rows[^1].Height;
        _templateScroll = global::System.Math.Clamp(_templateScroll + delta, 0f, MathF.Max(0f, height - TemplateListViewport().Height));
    }

    private ProjectHubCommand UpdateTemplateList()
    {
        if (BackButton.Contains(_mouseX, _mouseY))
        {
            _view = ProjectHubView.Templates;
            return ProjectHubCommand.None;
        }

        var viewport = TemplateListViewport();
        if (!viewport.Contains(_mouseX, _mouseY))
        {
            return ProjectHubCommand.None;
        }

        foreach (var (y, height, _, template) in TemplateRows())
        {
            var rect = new UiBox(viewport.X, viewport.Y + y - _templateScroll, viewport.Width, height);
            if (template is not null && rect.Contains(_mouseX, _mouseY))
            {
                OpenPrompt(PromptPurpose.NewFromTemplate, new TextPromptOptions("Name your project", $"A new project from the template {template.Name}: your own copy, with its own Id.",
                    "Create", ProjectStore.MaxNameLength, Initial: template.Name), null, template);
                return ProjectHubCommand.None;
            }
        }

        return ProjectHubCommand.None;
    }

    private void DrawTemplateList()
    {
        var back = BackButton;
        if (IsHoverable(back))
        {
            _screenUi.DrawRect(back.X, back.Y, back.Width, back.Height, CardHover);
        }

        UiIcons.DrawBackArrow(_screenUi, back.X + back.Width * 0.5f, back.Y + back.Height * 0.5f, 16f, Heading);
        var left = ContentLeft(_screenWidth) + BackButtonSize + 8f;
        _screenUi.DrawString(left, ContentTop, "Templates", Heading, HeadingScale, FontWeight.SemiBold);
        _screenUi.DrawString(left, ContentTop + 38f, "A project made from a template is your own copy, with its own Id.", Muted, SubtitleScale);

        var viewport = TemplateListViewport();
        _screenUi.SetClip(new UiClip(viewport.X - 2f, viewport.Y, viewport.Width + 4f, viewport.Height));
        foreach (var (y, height, heading, template) in TemplateRows())
        {
            var top = viewport.Y + y - _templateScroll;
            if (top + height < viewport.Y || top > viewport.Y + viewport.Height)
            {
                continue;
            }

            if (heading is not null)
            {
                _screenUi.DrawString(viewport.X, top + 6f, heading, Muted, SectionScale, FontWeight.SemiBold);
                continue;
            }

            var rect = new UiBox(viewport.X, top, viewport.Width, height);
            _screenUi.DrawRect(rect.X, rect.Y, rect.Width, rect.Height, IsHoverable(rect) && viewport.Contains(_mouseX, _mouseY) ? CardHover : Card);
            _screenUi.DrawString(rect.X + 14f, rect.Y + 8f, Fit(template!.Name, rect.Width - 140f, NameScale, FontWeight.SemiBold), NameText, NameScale, FontWeight.SemiBold);
            _screenUi.DrawString(rect.X + 14f, rect.Y + 31f, Fit(template.Description, rect.Width - 28f, MetaScale), Muted, MetaScale);
            var source = template.Source == TemplateSource.BuiltIn ? "Built-in" : "Yours";
            var width = _screenUi.MeasureWidth(source, BadgeScale);
            _screenUi.DrawString(rect.X + rect.Width - 14f - width, rect.Y + 10f, source, Muted, BadgeScale);
        }

        _screenUi.SetClip(null);
    }

    // ---- The running job

    private UiBox JobPanel()
    {
        var width = MathF.Min(520f, _screenWidth - 40f);
        return new UiBox((_screenWidth - width) * 0.5f, (_screenHeight - 150f) * 0.5f, width, 150f);
    }

    internal UiBox JobCancelButton()
    {
        var panel = JobPanel();
        var width = ButtonWidth("Cancel");
        return new UiBox(panel.X + panel.Width - 20f - width, panel.Y + panel.Height - 20f - ButtonRowHeight, width, ButtonRowHeight);
    }

    private void DrawJob()
    {
        if (_job is not { } job)
        {
            return;
        }

        _screenUi.DrawRect(0f, 0f, _screenWidth, _screenHeight, new Vector3(0f, 0f, 0f), 0.45f);
        var panel = JobPanel();
        _screenUi.DrawRect(panel.X - 1f, panel.Y - 1f, panel.Width + 2f, panel.Height + 2f, MenuBorder);
        _screenUi.DrawRect(panel.X, panel.Y, panel.Width, panel.Height, MenuPanel);
        _screenUi.DrawString(panel.X + 20f, panel.Y + 18f, Fit(job.Title, panel.Width - 40f, NameScale, FontWeight.SemiBold), NameText, NameScale, FontWeight.SemiBold);
        var detail = job.Cancelling ? "Cancelling: what was started is undone; nothing half-done stays." : job.Detail;
        _screenUi.DrawString(panel.X + 20f, panel.Y + 48f, Fit(detail, panel.Width - 40f, MetaScale), Muted, MetaScale);
        var bar = new UiBox(panel.X + 20f, panel.Y + 76f, panel.Width - 40f, 8f);
        _screenUi.DrawRect(bar.X, bar.Y, bar.Width, bar.Height, ProgressTrack);
        _screenUi.DrawRect(bar.X, bar.Y, MathF.Max(2f, bar.Width * (float)job.Fraction), bar.Height, Accent);
        _screenUi.DrawString(panel.X + 20f, panel.Y + 96f, string.Create(CultureInfo.InvariantCulture, $"{job.Fraction * 100:0}%"), Muted, MetaScale);
        if (!job.Cancelling)
        {
            var cancel = JobCancelButton();
            var hovered = cancel.Contains(_mouseX, _mouseY);
            _screenUi.DrawRect(cancel.X, cancel.Y, cancel.Width, cancel.Height, hovered ? ButtonHover : Card);
            _screenUi.DrawBorderRect(cancel.X, cancel.Y, cancel.Width, cancel.Height, MenuBorder, 1f);
            DrawCentered(cancel, "Cancel", NameText, MetaScale, FontWeight.Regular);
        }
    }
}
