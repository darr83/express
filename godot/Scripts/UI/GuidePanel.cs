using System;
using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Core.Staff;
using SupermarketTycoon.Core.Stock;
using SupermarketTycoon.Persistence;

namespace SupermarketTycoon.UI;

/// <summary>
/// The getting-started list for a new store. It ticks steps off by looking at the store itself, so it
/// is right whatever order things are done in, and goes away for good when the first customer has paid.
/// </summary>
public partial class GuidePanel : PanelContainer
{
    private sealed record Step(string Text, string Hint, Func<Simulation, bool> Done);

    private static readonly Step[] Steps =
    {
        new("Lay a floor", "Build menu, Floors: drag out a rectangle. 12 × 10 m is plenty to begin with.", s => IndoorTiles(s.Building) >= 20),
        new("Put walls round it", "Walls: hold Shift and drag to build a whole room at once.", s => s.Building.Walls.Count >= 12),
        new("Add a door", "Doors and windows: click a wall. Customers walk in from the edge of the plot.", s => Any(s, o => o.Kind == OpeningKind.Door)),
        new("Place some shelves", "Shelving and Refrigeration: the space in front must stay clear.", s => Fixtures(s, d => d.IsStockable) >= 3),
        new("Place a checkout", "Checkout: a counter till is cheapest. Self-service needs no cashier.", s => s.Customers.Lanes.Count > 0),
        new("Build somewhere to store stock", "Warehouse: racking or shelving, best in a room of its own.", s => Fixtures(s, d => d.StorageCases > 0) >= 1),
        new("Choose what to sell", "Click a shelf, pick a department and press Fill empty shelves.", s => Planned(s)),
        new("Order stock", "Products screen: Order to fill all shelves.", s => s.Stock.TotalOnOrderUnits > 0 || s.Stock.StockValue() > 0),
        new("Hire a cashier and a shelf stacker", "Staff screen: choose an applicant and press Hire.", s => Has(s, StaffRole.ShelfStacker) && (Has(s, StaffRole.Cashier) || SelfService(s))),
        new("Start the clock", "Press Space. The doors open at 07:00.", s => s.Clock.Speed > 0 || s.Clock.TotalMinutes > 6 * 60 + 5),
        new("Serve your first customer", "Keep an eye on the queue and the shelves.", s => s.Customers.ServedAllTime + s.Customers.Today.Served > 0),
    };

    private readonly List<Label> _rows = new();
    private Label _hint = null!;
    private Simulation? _sim;
    private double _refresh;
    private bool _finished;

    /// <summary>Hidden while something else needs the space.</summary>
    public bool Covered { get; set; }

    public int DoneCount { get; private set; }

    public void Setup()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        GrowHorizontal = GrowDirection.Begin;
        OffsetRight = -10;
        OffsetTop = 104;
        AddThemeStyleboxOverride("panel", GameTheme.Card());
        MarginContainer margin = UIRoot.Margin(14, 10);
        AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 4);
        margin.AddChild(column);
        var header = new HBoxContainer();
        Label title = GameTheme.Title("Getting started", 17);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(title);
        header.AddChild(UIRoot.MakeButton("Hide", "Hide this list. It can be turned back on in Settings.", () => GameOptions.ShowGuide = false));
        column.AddChild(header);
        foreach (Step step in Steps)
        {
            var row = new Label { Text = step.Text };
            column.AddChild(row);
            _rows.Add(row);
        }

        _hint = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(290, 0) };
        _hint.AddThemeColorOverride("font_color", GameTheme.Gold);
        _hint.AddThemeFontSizeOverride("font_size", 14);
        column.AddChild(new HSeparator());
        column.AddChild(_hint);
    }

    public void Bind(Simulation sim)
    {
        _sim = sim;
        _refresh = 0;
        // Only a store that has yet to serve anybody needs showing how.
        _finished = sim.Customers.ServedAllTime > 0;
    }

    public override void _Process(double delta)
    {
        if (_sim is null) return;
        _refresh -= delta;
        if (_refresh > 0) return;
        _refresh = 0.5;
        Visible = !_finished && !Covered && GameOptions.ShowGuide;
        if (!Visible) return;

        int next = -1, done = 0;
        for (int i = 0; i < Steps.Length; i++)
        {
            bool ok = Steps[i].Done(_sim);
            if (ok) done++;
            else if (next < 0) next = i;
            _rows[i].Text = (ok ? "✓  " : i == next ? "▶  " : "○  ") + Steps[i].Text;
            _rows[i].Modulate = ok ? new Color(0.55f, 0.9f, 0.68f, 0.75f) : i == next ? Colors.White : new Color(1, 1, 1, 0.6f);
        }

        DoneCount = done;
        if (next < 0) _finished = true;
        else _hint.Text = Steps[next].Hint;
    }

    private static int IndoorTiles(BuildingModel b)
    {
        int n = 0;
        for (int z = 0; z < b.DepthTiles; z++)
            for (int x = 0; x < b.WidthTiles; x++)
                if (b.HasIndoorFloor(new TilePos(x, z))) n++;
        return n;
    }

    private static bool Any(Simulation s, Func<OpeningDef, bool> which)
    {
        foreach (PlacedOpening o in s.Building.Openings.Values)
            if (which(s.Building.DefOf(o))) return true;
        return false;
    }

    private static int Fixtures(Simulation s, Func<EquipmentDef, bool> which)
    {
        int n = 0;
        foreach (PlacedObject o in s.Building.Objects.Values)
            if (which(s.Building.DefOf(o))) n++;
        return n;
    }

    private static bool Planned(Simulation s)
    {
        foreach (FixtureStock f in s.Stock.Fixtures.Values)
            if (!f.IsEmptyPlan) return true;
        return false;
    }

    private static bool Has(Simulation s, StaffRole role)
    {
        foreach (Employee e in s.Staff.Employees)
            if (e.Role == role) return true;
        return false;
    }

    private static bool SelfService(Simulation s)
    {
        foreach (PlacedObject o in s.Building.Objects.Values)
            if (s.Building.DefOf(o).Checkout == CheckoutKind.SelfService) return true;
        return false;
    }
}
