using System;
using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core;
using SupermarketTycoon.Persistence;

namespace SupermarketTycoon.UI;

/// <summary>
/// The first thing a player sees: the name of the game and the way in, over a live view of a trading store.
/// </summary>
public partial class TitleScreen : Control
{
    private UIRoot _ui = null!;
    private Button _continue = null!;
    private Label _continueDetail = null!;
    private int _continueSlot = -1;

    public void Setup(UIRoot ui)
    {
        _ui = ui;
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        // Dark on the left, where the words are, clearing to the right, where the store is.
        var gradient = new Gradient { Offsets = new[] { 0f, 0.34f, 0.72f }, Colors = new[] { new Color("#0d1722f2"), new Color("#0d1722c4"), new Color("#0d172200") } };
        var shade = new TextureRect
        {
            Texture = new GradientTexture2D { Gradient = gradient, Width = 512, Height = 4 },
            StretchMode = TextureRect.StretchModeEnum.Scale, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = MouseFilterEnum.Ignore,
        };
        shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(shade);

        var margin = UIRoot.Margin(84, 0);
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.LeftWide);
        margin.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(margin);
        var column = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 8);
        margin.AddChild(column);

        var strap = new Label { Text = "BUILD IT.  STOCK IT.  RUN IT." };
        strap.AddThemeFontOverride("font", GameTheme.SemiBold);
        strap.AddThemeFontSizeOverride("font_size", 16);
        strap.AddThemeColorOverride("font_color", GameTheme.AccentBright);
        column.AddChild(strap);
        Label first = GameTheme.Title("Supermarket", 72), second = GameTheme.Title("Tycoon", 72);
        var name = new VBoxContainer();
        name.AddThemeConstantOverride("separation", -16);
        name.AddChild(first);
        name.AddChild(second);
        column.AddChild(name);
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 22) });

        _continue = GameTheme.Primary(Entry("Continue", Continue));
        column.AddChild(_continue);
        _continueDetail = new Label { Modulate = new Color(1, 1, 1, 0.7f) };
        _continueDetail.AddThemeFontSizeOverride("font_size", 14);
        column.AddChild(_continueDetail);
        column.AddChild(Entry("New store", () => _ui.NewGame.Open()));
        column.AddChild(Entry("Load store", () => _ui.OpenLoad()));
        column.AddChild(Entry("Settings", () => _ui.Settings.Open()));
        column.AddChild(Entry("How to play", () => _ui.Help.Open()));
        column.AddChild(Entry("Quit", () => GetTree().Quit()));

        var version = new Label { Text = $"Version {Simulation.GameVersion}", Modulate = new Color(1, 1, 1, 0.5f), MouseFilter = MouseFilterEnum.Ignore };
        version.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight);
        version.OffsetLeft = -140;
        version.OffsetTop = -36;
        AddChild(version);
    }

    private static Button Entry(string text, Action pressed)
    {
        Button button = UIRoot.MakeButton(text, "", pressed);
        button.CustomMinimumSize = new Vector2(300, 48);
        button.Alignment = HorizontalAlignment.Left;
        button.AddThemeFontSizeOverride("font_size", 19);
        button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        return button;
    }

    public void Open()
    {
        // The most recently saved store, whichever slot it is in.
        SaveSlotInfo? latest = null;
        foreach (SaveSlotInfo info in SaveSlotService.ListSlots(withAutosave: true))
            if (info.Meta is not null && (latest?.Meta is null || info.Meta.SavedAtUtc > latest.Meta.SavedAtUtc)) latest = info;
        _continueSlot = latest?.Slot ?? -1;
        _continue.Visible = _continueDetail.Visible = latest is not null;
        if (latest?.Meta is { } meta) _continueDetail.Text = $"    {meta.Name}, saved {meta.SavedAtUtc.ToLocalTime():d MMM yyyy, HH:mm}";
        Visible = true;
    }

    private void Continue()
    {
        (string? error, IReadOnlyList<string> _) = GameRoot.Instance.LoadFromSlot(_continueSlot);
        if (error is not null) _ui.Notify(error);
    }
}

/// <summary>A dimmed screen with a card in the middle, shared by the pause menu, settings and help.</summary>
public abstract partial class CardScreen : Control
{
    protected VBoxContainer Column { get; private set; } = null!;

    protected void BuildCard(string title, float width)
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var dim = new ColorRect { Color = new Color(0.03f, 0.05f, 0.08f, 0.62f), MouseFilter = MouseFilterEnum.Ignore };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(centre);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(width, 0) };
        panel.AddThemeStyleboxOverride("panel", GameTheme.Card(12));
        centre.AddChild(panel);
        MarginContainer margin = UIRoot.Margin(26, 22);
        panel.AddChild(margin);
        Column = new VBoxContainer();
        Column.AddThemeConstantOverride("separation", 10);
        margin.AddChild(Column);
        Column.AddChild(GameTheme.Title(title, 26));
    }

    public virtual void Open() => Visible = true;

    public virtual void Close() => Visible = false;

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (!Visible || @event is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }) return;
        Close();
        GetViewport().SetInputAsHandled();
    }
}

/// <summary>The menu behind Esc: carry on, save, load, change settings or leave.</summary>
public partial class PauseMenu : CardScreen
{
    private int _speed;

    public void Setup(UIRoot ui)
    {
        BuildCard("Paused", 340);
        Column.AddChild(GameTheme.Primary(Entry("Resume", Close)));
        Column.AddChild(Entry("Save store", () => ui.OpenSave()));
        Column.AddChild(Entry("Load store", () => ui.OpenLoad()));
        Column.AddChild(Entry("Settings", () => ui.Settings.Open()));
        Column.AddChild(Entry("How to play", () => ui.Help.Open()));
        Column.AddChild(new HSeparator());
        Column.AddChild(Entry("Main menu", () => ui.LeaveStore(quit: false)));
        Column.AddChild(Entry("Quit game", () => ui.LeaveStore(quit: true)));
        var note = new Label { Text = "Your store is saved automatically when you leave.", Modulate = new Color(1, 1, 1, 0.6f), HorizontalAlignment = HorizontalAlignment.Center };
        note.AddThemeFontSizeOverride("font_size", 13);
        Column.AddChild(note);
    }

    private static Button Entry(string text, Action pressed)
    {
        Button button = UIRoot.MakeButton(text, "", pressed);
        button.CustomMinimumSize = new Vector2(0, 42);
        button.AddThemeFontSizeOverride("font_size", 17);
        return button;
    }

    public override void Open()
    {
        if (Visible) return;
        _speed = GameRoot.Instance.Sim.Clock.Speed;
        GameRoot.Instance.Sim.Clock.SetSpeed(0);
        base.Open();
    }

    public override void Close()
    {
        if (Visible && _speed != 0) GameRoot.Instance.Sim.Clock.SetSpeed(_speed);
        base.Close();
    }

    /// <summary>Shuts the menu without touching the clock, because another store has taken this one's place.</summary>
    public void Dismiss() => Visible = false;
}

/// <summary>Screen, graphics, sound and saving.</summary>
public partial class SettingsScreen : CardScreen
{
    private static readonly float[] Scales = { 0.85f, 1f, 1.15f, 1.3f, 1.5f };
    private static readonly int[] Autosaves = { 0, 2, 5, 10, 20 };

    public void Setup()
    {
        BuildCard("Settings", 560);
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 28);
        grid.AddThemeConstantOverride("v_separation", 10);
        Column.AddChild(grid);

        Heading(grid, "Screen");
        Toggle(grid, "Full screen", GameOptions.Fullscreen, on => GameOptions.Fullscreen = on);
        Toggle(grid, "Vertical sync", GameOptions.VSync, on => GameOptions.VSync = on);
        Choice(grid, "Interface size", new[] { "Small", "Normal", "Large", "Larger", "Largest" }, Nearest(Scales, GameOptions.InterfaceScale), i => GameOptions.InterfaceScale = Scales[i]);

        Heading(grid, "Graphics");
        Choice(grid, "Quality", new[] { "Low (fastest)", "Medium", "High", "Ultra" }, (int)GameOptions.Quality, i => GameOptions.Quality = (GraphicsQuality)i);
        Toggle(grid, "Day and night", GameOptions.DayAndNight, on => GameOptions.DayAndNight = on);

        Heading(grid, "Sound");
        Volume(grid, "Effects", GameOptions.EffectsVolume, v => GameOptions.EffectsVolume = v);
        Volume(grid, "Shop floor", GameOptions.AmbienceVolume, v => GameOptions.AmbienceVolume = v);
        Volume(grid, "Music", GameOptions.MusicVolume, v => GameOptions.MusicVolume = v);

        Heading(grid, "Game");
        Choice(grid, "Autosave", new[] { "Off", "Every 2 minutes", "Every 5 minutes", "Every 10 minutes", "Every 20 minutes" }, Math.Max(0, Array.IndexOf(Autosaves, GameOptions.AutosaveMinutes)), i => GameOptions.AutosaveMinutes = Autosaves[i]);
        Toggle(grid, "Getting-started guide", GameOptions.ShowGuide, on => GameOptions.ShowGuide = on);

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        Button done = GameTheme.Primary(UIRoot.MakeButton("Done", "Close the settings (Esc)", Close));
        done.CustomMinimumSize = new Vector2(120, 38);
        buttons.AddChild(done);
        Column.AddChild(buttons);
    }

    private static int Nearest(float[] values, float wanted)
    {
        int best = 0;
        for (int i = 1; i < values.Length; i++)
            if (Math.Abs(values[i] - wanted) < Math.Abs(values[best] - wanted)) best = i;
        return best;
    }

    private static void Heading(GridContainer grid, string text)
    {
        var label = new Label { Text = text };
        label.AddThemeFontOverride("font", GameTheme.SemiBold);
        label.AddThemeColorOverride("font_color", GameTheme.AccentBright);
        grid.AddChild(label);
        grid.AddChild(new Control());
    }

    private static void Row(GridContainer grid, string text, Control control)
    {
        grid.AddChild(new Label { Text = text, CustomMinimumSize = new Vector2(200, 0) });
        control.CustomMinimumSize = new Vector2(270, 32);
        control.FocusMode = FocusModeEnum.None;
        grid.AddChild(control);
    }

    private static void Toggle(GridContainer grid, string text, bool on, Action<bool> changed)
    {
        var box = new CheckButton { ButtonPressed = on, Alignment = HorizontalAlignment.Left };
        box.Toggled += value => changed(value);
        Row(grid, text, box);
    }

    private static void Choice(GridContainer grid, string text, string[] options, int selected, Action<int> changed)
    {
        var list = new OptionButton();
        foreach (string option in options) list.AddItem(option);
        list.Select(selected);
        list.ItemSelected += index => changed((int)index);
        Row(grid, text, list);
    }

    private static void Volume(GridContainer grid, string text, float value, Action<float> changed)
    {
        var slider = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, Value = value, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        slider.ValueChanged += v => changed((float)v);
        // Let the player hear what they have chosen.
        slider.DragEnded += _ => Audio.AudioDirector.Instance?.Play("chime", 0.2);
        Row(grid, text, slider);
    }
}

/// <summary>How to play, and what every key does.</summary>
public partial class HelpScreen : CardScreen
{
    private static readonly (string Key, string Does)[] Keys =
    {
        ("W A S D, arrows, middle-drag", "Move the view"), ("Mouse wheel, + and −", "Zoom"), ("Q and E", "Turn the view"),
        ("Left click", "Use the tool, select things, click a customer"), ("Shift-click or drag a box", "Select several things"),
        ("R", "Rotate what you are placing or have selected"), ("Delete", "Remove what is selected"), ("Ctrl+C, Ctrl+V, Ctrl+D", "Copy, paste, duplicate"),
        ("Ctrl+Z, Ctrl+Y", "Undo, redo"), ("Tab", "Walls: cut away, up or down"), ("G", "Show or hide the grid"),
        ("Space", "Pause and carry on"), ("1 2 3 4", "Speed 1×, 2×, 4×, 8×"), ("Esc", "Cancel, close a window, or open the menu"),
    };

    public void Setup()
    {
        BuildCard("How to play", 900);
        var sides = new HBoxContainer();
        sides.AddThemeConstantOverride("separation", 34);
        Column.AddChild(sides);

        sides.AddChild(new Label
        {
            CustomMinimumSize = new Vector2(400, 0), AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsVertical = SizeFlags.ShrinkBegin,
            Text = "Run a supermarket, from a corner shop to a hypermarket.\n\n" +
                   "Build. Lay a floor, put walls round it, and add a door. Place shelves, chillers, freezers and at least one checkout. Leave the space in front of everything clear.\n\n" +
                   "Stock. Click a shelf to plan what it sells, then order from the Products screen. Deliveries come by lorry and go into the stock room, so build some racking.\n\n" +
                   "Staff. Tills need cashiers, shelves need stackers, and deliveries need a warehouse assistant. Self-service checkouts run themselves.\n\n" +
                   "Trade. Press Space to start the clock. Customers judge you on choice, price, queues and cleanliness, and what they think decides how many come tomorrow.\n\n" +
                   "The alerts button at the top right tells you what needs you most.",
        });
        var keys = new GridContainer { Columns = 2 };
        keys.AddThemeConstantOverride("h_separation", 18);
        keys.AddThemeConstantOverride("v_separation", 6);
        foreach ((string key, string does) in Keys)
        {
            var name = new Label { Text = key };
            name.AddThemeColorOverride("font_color", GameTheme.Gold);
            keys.AddChild(name);
            keys.AddChild(new Label { Text = does });
        }

        sides.AddChild(keys);
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        Button done = GameTheme.Primary(UIRoot.MakeButton("Got it", "Close (Esc)", Close));
        done.CustomMinimumSize = new Vector2(120, 38);
        buttons.AddChild(done);
        Column.AddChild(buttons);
    }
}
