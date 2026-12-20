using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Views;

namespace SupermarketTycoon.UI;

/// <summary>
/// The whole 2D interface: top bar, build menu, hint bar and dialogs. It only reads the simulation and
/// asks the build controller or <see cref="GameRoot"/> to do things.
/// </summary>
public partial class UIRoot : CanvasLayer
{
    private Main _main = null!;
    private Simulation _sim = null!;
    private Control _root = null!;
    private Label _storeName = null!;
    private Label _stats = null!;
    private Button _undo = null!;
    private Button _redo = null!;
    private Button _walls = null!;
    private Button _grid = null!;
    private Button _zones = null!;
    private ConfirmationDialog _prompt = null!;
    private LineEdit _promptEdit = null!;
    private System.Action<string>? _onPrompt;
    private Label _toolTitle = null!;
    private Label _toolHint = null!;
    private Label _message = null!;
    private BuildMenu _buildMenu = null!;
    private SaveLoadDialog _saveLoad = null!;
    private ConfirmationDialog _confirm = null!;
    private AcceptDialog _notice = null!;
    private System.Action? _onConfirm;
    private bool _statsDirty = true;

    public void Setup(Main main)
    {
        _main = main;

        _root = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        BuildTopBar();
        BuildHintBar();

        _buildMenu = new BuildMenu { Name = "BuildMenu" };
        _root.AddChild(_buildMenu);
        _buildMenu.Setup(main.Build, GameRoot.Instance.Assets, main.Thumbnails, this);

        _saveLoad = new SaveLoadDialog { Name = "SaveLoadDialog" };
        _root.AddChild(_saveLoad);
        _saveLoad.Setup(this);
        _saveLoad.VisibilityChanged += UpdateInputEnabled;

        _confirm = new ConfirmationDialog { Name = "Confirm", Title = "Please confirm" };
        _confirm.Confirmed += () => _onConfirm?.Invoke();
        _confirm.VisibilityChanged += UpdateInputEnabled;
        AddChild(_confirm);

        _notice = new AcceptDialog { Name = "Notice", Title = "Supermarket Tycoon" };
        _notice.VisibilityChanged += UpdateInputEnabled;
        AddChild(_notice);

        _prompt = new ConfirmationDialog { Name = "Prompt", Title = "Supermarket Tycoon", MinSize = new Vector2I(360, 0) };
        _promptEdit = new LineEdit { MaxLength = 40, CustomMinimumSize = new Vector2(320, 0) };
        _prompt.AddChild(_promptEdit);
        _prompt.RegisterTextEnter(_promptEdit);
        _prompt.Confirmed += () =>
        {
            string text = _promptEdit.Text.Trim();
            if (text.Length > 0) _onPrompt?.Invoke(text);
        };
        _prompt.VisibilityChanged += UpdateInputEnabled;
        AddChild(_prompt);

        main.Build.ToolChanged += RefreshTool;
        main.Build.MessageChanged += OnMessage;
    }

    public void BindSimulation(Simulation sim)
    {
        if (_sim is not null) UnsubscribeSim();
        _sim = sim;
        _sim.Construction.HistoryChanged += OnHistoryChanged;
        _storeName.Text = GameRoot.Instance.StoreName;
        OnHistoryChanged();
        RefreshViewButtons();
        RefreshTool();
    }

    public override void _ExitTree()
    {
        if (_sim is not null) UnsubscribeSim();
    }

    private void UnsubscribeSim() => _sim.Construction.HistoryChanged -= OnHistoryChanged;

    // ---- top bar ----

    private void BuildTopBar()
    {
        var bar = new PanelContainer { Name = "TopBar" };
        bar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        _root.AddChild(bar);

        var margin = Margin(10, 6);
        bar.AddChild(margin);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        margin.AddChild(row);

        _storeName = new Label { Text = "My Supermarket" };
        _storeName.AddThemeFontSizeOverride("font_size", 20);
        row.AddChild(_storeName);
        row.AddChild(new VSeparator());

        row.AddChild(MakeButton("New", "Start again with an empty plot", () => ConfirmDiscard("Start a new store?", () => GameRoot.Instance.NewGame(new GameSettings()))));
        row.AddChild(MakeButton("Save", "Save this store to a slot", () => _saveLoad.Open(SaveLoadDialog.Mode.Save)));
        row.AddChild(MakeButton("Load", "Load a saved store", () => _saveLoad.Open(SaveLoadDialog.Mode.Load)));
        row.AddChild(new VSeparator());

        _undo = MakeButton("Undo", "Undo (Ctrl+Z)", () => _main.Build.Undo());
        _redo = MakeButton("Redo", "Redo (Ctrl+Y)", () => _main.Build.Redo());
        row.AddChild(_undo);
        row.AddChild(_redo);
        row.AddChild(new VSeparator());
        row.AddChild(MakeButton("Expand plot", "Add more land to one side of the plot", () => _main.Build.SetTool(new Build.ExpandPlotTool())));
        row.AddChild(new VSeparator());

        _walls = MakeButton("Walls", "Change how walls are shown (Tab)", () => _main.CycleWallMode());
        _grid = MakeButton("Grid", "Show or hide the grid (G)", () => _main.SetGridVisible(!_main.GridVisible));
        _zones = MakeButton("Zones", "Show or hide zones and room names", () => _main.SetZonesVisible(!_main.Zones.Shown));
        row.AddChild(_walls);
        row.AddChild(_grid);
        row.AddChild(_zones);
        row.AddChild(MakeButton("⟲", "Rotate the view left (Q)", () => _main.CameraRig.RotateView(-1)));
        row.AddChild(MakeButton("⟳", "Rotate the view right (E)", () => _main.CameraRig.RotateView(1)));

        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _stats = new Label();
        row.AddChild(_stats);
    }

    public void RefreshViewButtons()
    {
        _walls.Text = _main.Walls.Mode switch
        {
            WallViewMode.Cutaway => "Walls: Cutaway",
            WallViewMode.Up => "Walls: Up",
            _ => "Walls: Down",
        };
        _grid.Text = _main.GridVisible ? "Grid: On" : "Grid: Off";
        _zones.Text = _main.Zones.Shown ? "Zones: On" : "Zones: Off";
    }

    private void OnHistoryChanged()
    {
        _undo.Disabled = !_sim.Construction.CanUndo;
        _redo.Disabled = !_sim.Construction.CanRedo;
        _undo.TooltipText = _sim.Construction.UndoDescription is { } u ? $"Undo: {u} (Ctrl+Z)" : "Nothing to undo";
        _redo.TooltipText = _sim.Construction.RedoDescription is { } r ? $"Redo: {r} (Ctrl+Y)" : "Nothing to redo";
        _statsDirty = true;
    }

    public override void _Process(double delta)
    {
        if (!_statsDirty || _sim is null) return;
        _statsDirty = false;
        BuildingModel b = _sim.Building;
        int floor = 0;
        for (int z = 0; z < b.DepthTiles; z++)
            for (int x = 0; x < b.WidthTiles; x++)
                if (b.HasFloor(new TilePos(x, z))) floor++;
        int windows = 0;
        foreach (PlacedOpening o in b.Openings.Values)
            if (b.DefOf(o).Kind == OpeningKind.Window) windows++;
        _stats.Text = $"Plot {b.WidthTiles} × {b.DepthTiles} m   Floor {floor} m²   Doors {b.Openings.Count - windows}   Windows {windows}   Items {b.Objects.Count}";
    }

    // ---- hint bar ----

    private void BuildHintBar()
    {
        var bar = new PanelContainer { Name = "HintBar" };
        bar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        bar.GrowVertical = Control.GrowDirection.Begin;
        _root.AddChild(bar);

        var margin = Margin(10, 5);
        bar.AddChild(margin);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        margin.AddChild(row);

        _toolTitle = new Label();
        _toolTitle.AddThemeColorOverride("font_color", new Color("#ffd866"));
        row.AddChild(_toolTitle);
        _toolHint = new Label { Modulate = new Color(1, 1, 1, 0.8f) };
        row.AddChild(_toolHint);
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _message = new Label();
        row.AddChild(_message);
        row.AddChild(new VSeparator());
        row.AddChild(new Label
        {
            Text = "Move: WASD or middle-drag    Zoom: wheel    Rotate view: Q / E",
            Modulate = new Color(1, 1, 1, 0.6f),
        });
    }

    private void RefreshTool()
    {
        _toolTitle.Text = _main.Build.Tool.Title;
        _toolHint.Text = _main.Build.Tool.Hint;
        _buildMenu.SyncWithTool();
    }

    private void OnMessage(string text, bool isError)
    {
        _message.Text = text;
        _message.AddThemeColorOverride("font_color", isError ? new Color("#ff7b6b") : new Color("#c8f0c8"));
    }

    // ---- dialogs ----

    /// <summary>Runs <paramref name="action"/> straight away, or after confirmation if work would be lost.</summary>
    public void ConfirmDiscard(string question, System.Action action)
    {
        if (!GameRoot.Instance.HasUnsavedChanges)
        {
            action();
            return;
        }

        Confirm($"{question}\nChanges since your last save will be lost.", action);
    }

    public void Confirm(string text, System.Action action)
    {
        _onConfirm = action;
        _confirm.DialogText = text;
        _confirm.PopupCentered();
    }

    /// <summary>Asks the player for a short piece of text, such as a name. Nothing happens if they cancel or leave it empty.</summary>
    public void PromptText(string title, string initial, System.Action<string> onAccepted)
    {
        _onPrompt = onAccepted;
        _prompt.Title = title;
        _promptEdit.Text = initial;
        _prompt.PopupCentered();
        _promptEdit.GrabFocus();
        _promptEdit.SelectAll();
    }

    /// <summary>The text prompt window and its text box, for automated tests.</summary>
    public (ConfirmationDialog Dialog, LineEdit Edit) Prompt => (_prompt, _promptEdit);

    public void Notify(string text)
    {
        _notice.DialogText = text;
        _notice.PopupCentered();
    }

    public void ShowStatus(string text, bool isError = false) => OnMessage(text, isError);

    private void UpdateInputEnabled() =>
        _main.Build.InputEnabled = !_saveLoad.Visible && !_confirm.Visible && !_notice.Visible && !_prompt.Visible;

    // ---- helpers ----

    public static MarginContainer Margin(int horizontal, int vertical)
    {
        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", horizontal);
        margin.AddThemeConstantOverride("margin_right", horizontal);
        margin.AddThemeConstantOverride("margin_top", vertical);
        margin.AddThemeConstantOverride("margin_bottom", vertical);
        return margin;
    }

    public static Button MakeButton(string text, string tooltip, System.Action onPressed)
    {
        var button = new Button { Text = text, TooltipText = tooltip, FocusMode = Control.FocusModeEnum.None };
        button.Pressed += onPressed;
        return button;
    }
}
