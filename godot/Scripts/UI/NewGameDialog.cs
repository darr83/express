using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Economy;

namespace SupermarketTycoon.UI;

/// <summary>
/// The sandbox settings for a new store: its name, the money and land to start with, and which of the
/// game's rules are switched on.
/// </summary>
public partial class NewGameDialog : Control
{
    private static readonly long[] Money = { 50_000_00, 100_000_00, 250_000_00, 500_000_00, 1_000_000_00, 5_000_000_00 };

    private static readonly (string Name, int Width, int Depth)[] Plots =
    {
        ("Corner shop plot", 32, 24), ("Convenience store plot", 48, 32), ("Supermarket plot", 72, 48),
        ("Superstore plot", 104, 72), ("Hypermarket plot", 152, 104), ("Largest", Simulation.MaxPlotSide, Simulation.MaxPlotSide),
    };

    private LineEdit _name = null!;
    private OptionButton _money = null!;
    private OptionButton _plot = null!;
    private CheckBox _unlimited = null!;
    private CheckBox _freeBuild = null!;
    private CheckBox _instant = null!;
    private CheckBox _shoplifting = null!;
    private CheckBox _breakdowns = null!;
    private CheckBox _sunday = null!;
    private Label _summary = null!;

    public void Setup()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;   // blocks clicks to the world while open

        var dim = new ColorRect { Color = new Color(0, 0, 0, 0.55f), MouseFilter = MouseFilterEnum.Ignore };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(centre);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(620, 0) };
        panel.AddThemeStyleboxOverride("panel", UIRoot.SolidPanel());
        centre.AddChild(panel);
        MarginContainer margin = UIRoot.Margin(18, 14);
        panel.AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        margin.AddChild(column);

        var title = new Label { Text = "New store" };
        title.AddThemeFontSizeOverride("font_size", 22);
        column.AddChild(title);

        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 8);
        column.AddChild(grid);
        grid.AddChild(new Label { Text = "Store name" });
        _name = new LineEdit { MaxLength = 40, CustomMinimumSize = new Vector2(380, 0), Text = "My Supermarket" };
        grid.AddChild(_name);
        grid.AddChild(new Label { Text = "Starting money" });
        _money = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (long m in Money) _money.AddItem(Finance.Format(m));
        _money.Select(2);
        _money.ItemSelected += _ => Refresh();
        grid.AddChild(_money);
        grid.AddChild(new Label { Text = "Plot of land" });
        _plot = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach ((string name, int w, int d) in Plots) _plot.AddItem($"{name}, {w} × {d} m");
        _plot.Select(1);
        _plot.ItemSelected += _ => Refresh();
        grid.AddChild(_plot);

        column.AddChild(new HSeparator());
        column.AddChild(StaffWindow.Heading("Sandbox rules"));
        _unlimited = Option(column, "Unlimited money", "Nothing is ever refused for lack of money and the bank balance never falls.", false);
        _freeBuild = Option(column, "Free construction", "Floors, walls, equipment and land cost nothing.", false);
        _instant = Option(column, "Instant deliveries", "Stock you order appears in the warehouse at once, with no lorry and no delivery charge.", false);
        _shoplifting = Option(column, "Shoplifting", "A few customers leave without paying unless a security guard stops them.", true);
        _breakdowns = Option(column, "Equipment breakdowns", "Tills, fridges, freezers and ovens fail now and then and need mending.", true);
        _sunday = Option(column, "Sunday trading rules", "Large stores open six hours on Sunday and close on Easter Sunday and Christmas Day.", true);

        _summary = new Label { Modulate = new Color(1, 1, 1, 0.8f), AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(560, 0) };
        column.AddChild(_summary);

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddThemeConstantOverride("separation", 10);
        buttons.AddChild(UIRoot.MakeButton("Back to my store", "Keep playing the current store (Esc)", () => Visible = false));
        buttons.AddChild(UIRoot.MakeButton("Start new store", "Begin with an empty plot and these settings", Start));
        column.AddChild(buttons);
        Refresh();
    }

    private CheckBox Option(Container parent, string text, string tip, bool on)
    {
        var box = new CheckBox { Text = text, TooltipText = tip, ButtonPressed = on, FocusMode = FocusModeEnum.None };
        box.Toggled += _ => Refresh();
        parent.AddChild(box);
        return box;
    }

    public void Open()
    {
        _name.Text = "My Supermarket";
        Refresh();
        Visible = true;
    }

    /// <summary>The settings as chosen in the window.</summary>
    public GameSettings Chosen
    {
        get
        {
            (string _, int w, int d) = Plots[Mathf.Max(0, _plot.Selected)];
            return new GameSettings
            {
                PlotWidthTiles = w, PlotDepthTiles = d, StartingMoneyPence = Money[Mathf.Max(0, _money.Selected)],
                UnlimitedMoney = _unlimited.ButtonPressed, FreeConstruction = _freeBuild.ButtonPressed, InstantDeliveries = _instant.ButtonPressed,
                Shoplifting = _shoplifting.ButtonPressed, Breakdowns = _breakdowns.ButtonPressed, SundayTradingRules = _sunday.ButtonPressed,
            };
        }
    }

    /// <summary>Sets the choices from code (for automated tests).</summary>
    public void Choose(int money, int plot, bool unlimited, bool freeBuild, bool instant)
    {
        _money.Select(money);
        _plot.Select(plot);
        _unlimited.ButtonPressed = unlimited;
        _freeBuild.ButtonPressed = freeBuild;
        _instant.ButtonPressed = instant;
        Refresh();
    }

    private void Refresh()
    {
        GameSettings s = Chosen;
        long land = (long)s.PlotWidthTiles * s.PlotDepthTiles;
        _summary.Text = $"{land:N0} m² of land. " +
                        (s.UnlimitedMoney ? "Money is no object." : s.FreeConstruction ? "Building is free; stock, wages and bills are not."
                            : $"You have {Finance.Format(s.StartingMoneyPence)} to build, stock and staff the store. The plot can be expanded later at {Finance.Format(BuildingValue.LandPencePerTile)} a square metre.");
    }

    private void Start()
    {
        GameSettings settings = Chosen;
        string name = _name.Text.Trim();
        Visible = false;
        GameRoot.Instance.NewGame(settings, name);
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (!Visible || @event is not InputEventKey { Pressed: true, Keycode: Key.Escape }) return;
        Visible = false;
        GetViewport().SetInputAsHandled();
    }
}
