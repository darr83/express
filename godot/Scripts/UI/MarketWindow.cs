using System;
using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Products;
using SupermarketTycoon.Core.Time;

namespace SupermarketTycoon.UI;

/// <summary>
/// The market screen: who supplies each department and on what terms, the lorries on their way, what is
/// happening in the trade, and the competitors.
/// </summary>
public partial class MarketWindow : PanelContainer
{
    private Simulation _sim = null!;
    private Tree _departments = null!;
    private Tree _suppliers = null!;
    private Tree _deliveries = null!;
    private Tree _events = null!;
    private Tree _news = null!;
    private Tree _competitors = null!;
    private OptionButton _choice = null!;
    private Label _chosen = null!;
    private Label _summary = null!;
    private Label _waiting = null!;
    private Label _position = null!;
    private Label _message = null!;
    private CheckBox _instant = null!;
    private readonly List<int> _choiceSuppliers = new();
    private int _department = -1;
    private int _supplier = -1;
    private bool _dirty = true;
    private double _refresh;

    public void Setup()
    {
        Visible = false;
        AnchorLeft = AnchorRight = AnchorTop = AnchorBottom = 0.5f;
        OffsetLeft = -640;
        OffsetRight = 640;
        OffsetTop = -360;
        OffsetBottom = 360;
        AddThemeStyleboxOverride("panel", UIRoot.SolidPanel());

        MarginContainer margin = UIRoot.Margin(14, 10);
        AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        margin.AddChild(column);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 16);
        column.AddChild(header);
        var title = new Label { Text = "Market" };
        title.AddThemeFontSizeOverride("font_size", 20);
        header.AddChild(title);
        _summary = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, Modulate = new Color(1, 1, 1, 0.8f), ClipText = true };
        header.AddChild(_summary);
        header.AddChild(UIRoot.MakeButton("Close", "Close the market screen", () => Visible = false));

        var tabs = new TabContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddChild(tabs);

        // ---- suppliers ----
        var supply = new VBoxContainer { Name = "Suppliers" };
        supply.AddThemeConstantOverride("separation", 6);
        tabs.AddChild(supply);
        supply.AddChild(StaffWindow.Heading("Who supplies each department"));
        _departments = StaffWindow.MakeTree(new[] { "Department", "Market price", "Supplier", "You pay", "Delivers", "Delivery charge", "Minimum order" },
            new[] { 190, 110, 0, 90, 150, 120, 120 }, 2);
        _departments.CustomMinimumSize = new Vector2(0, 250);
        _departments.ItemSelected += () =>
        {
            _department = _departments.GetSelected()?.GetMetadata(0).AsInt32() ?? -1;
            RefreshChoice();
        };
        supply.AddChild(_departments);
        var pick = new HBoxContainer();
        pick.AddThemeConstantOverride("separation", 8);
        supply.AddChild(pick);
        _chosen = new Label { Text = "Select a department to change its supplier", CustomMinimumSize = new Vector2(300, 0) };
        pick.AddChild(_chosen);
        _choice = new OptionButton { FocusMode = FocusModeEnum.None, TooltipText = "The supplier that orders for this department go to", CustomMinimumSize = new Vector2(420, 0) };
        _choice.ItemSelected += index =>
        {
            if (_department < 0 || index < 0 || index >= _choiceSuppliers.Count) return;
            int supplier = _choiceSuppliers[(int)index];
            bool ok = _sim.Market.SetPreferredSupplier(_department, supplier);
            Say(ok ? $"{_sim.Registry.Products.Departments[_department].Name} now comes from {SupplierDef.All[supplier].Name}" : "They cannot supply that at the moment", !ok);
            _dirty = true;
        };
        pick.AddChild(_choice);

        supply.AddChild(StaffWindow.Heading("The suppliers"));
        _suppliers = StaffWindow.MakeTree(new[] { "Supplier", "Prices", "Delivers", "Charge", "Minimum", "Reliable", "Freshness", "Contract" },
            new[] { 0, 80, 150, 80, 90, 80, 90, 190 }, 0);
        _suppliers.SizeFlagsVertical = SizeFlags.ExpandFill;
        _suppliers.ItemSelected += () => _supplier = _suppliers.GetSelected()?.GetMetadata(0).AsInt32() ?? -1;
        supply.AddChild(_suppliers);
        var deal = new HBoxContainer();
        deal.AddThemeConstantOverride("separation", 12);
        supply.AddChild(deal);
        deal.AddChild(UIRoot.MakeButton($"Sign a four-week contract ({Finance.Format(SupplierDef.ContractFeePence)})",
            $"Takes {Percent(SupplierDef.ContractDiscount)} off everything the selected supplier sells for {SupplierDef.ContractDays} days", () =>
            {
                if (_supplier < 0)
                {
                    Say("Select a supplier first", true);
                    return;
                }

                bool ok = _sim.Market.SignContract(_supplier);
                Say(ok ? $"Contract signed with {SupplierDef.All[_supplier].Name}" : "No contract: you already have one, they are not trading, or there is not the money", !ok);
                _dirty = true;
            }));
        _instant = new CheckBox { Text = "Sandbox: instant deliveries", TooltipText = "Stock you order appears in the warehouse at once, with no lorry and no delivery charge", FocusMode = FocusModeEnum.None };
        _instant.Toggled += on =>
        {
            if (_sim.Market.InstantDeliveries != on) _sim.Market.InstantDeliveries = on;
        };
        deal.AddChild(_instant);

        // ---- deliveries ----
        var lorries = new VBoxContainer { Name = "Deliveries" };
        tabs.AddChild(lorries);
        _waiting = new Label();
        lorries.AddChild(_waiting);
        _deliveries = StaffWindow.MakeTree(new[] { "Supplier", "Ordered", "Due", "Cases", "Goods", "Delivery charge", "Status" }, new[] { 0, 130, 170, 70, 110, 120, 260 }, 0);
        _deliveries.SizeFlagsVertical = SizeFlags.ExpandFill;
        lorries.AddChild(_deliveries);

        // ---- events ----
        var trade = new VBoxContainer { Name = "Events and news" };
        tabs.AddChild(trade);
        trade.AddChild(StaffWindow.Heading("Happening now"));
        _events = StaffWindow.MakeTree(new[] { "Event", "What it means", "Until" }, new[] { 190, 0, 140 }, 1);
        _events.CustomMinimumSize = new Vector2(0, 170);
        trade.AddChild(_events);
        trade.AddChild(StaffWindow.Heading("News"));
        _news = StaffWindow.MakeTree(new[] { "Date", "" }, new[] { 130, 0 }, 1);
        _news.SizeFlagsVertical = SizeFlags.ExpandFill;
        trade.AddChild(_news);

        // ---- competitors ----
        var rivals = new VBoxContainer { Name = "Competitors" };
        tabs.AddChild(rivals);
        _position = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        rivals.AddChild(_position);
        _competitors = StaffWindow.MakeTree(new[] { "Store", "About", "Prices", "Quality", "This week" }, new[] { 170, 0, 150, 110, 170 }, 1);
        _competitors.SizeFlagsVertical = SizeFlags.ExpandFill;
        rivals.AddChild(_competitors);

        _message = new Label();
        column.AddChild(_message);
    }

    public void Bind(Simulation sim)
    {
        if (_sim is not null) _sim.Market.Changed -= MarkDirty;
        _sim = sim;
        _sim.Market.Changed += MarkDirty;
        _department = -1;
        _supplier = -1;
        _dirty = true;
    }

    public override void _ExitTree()
    {
        if (_sim is not null) _sim.Market.Changed -= MarkDirty;
    }

    private void MarkDirty() => _dirty = true;

    public void Open()
    {
        Visible = true;
        _dirty = true;
        Say("", false);
    }

    public override void _Process(double delta)
    {
        if (!Visible || _sim is null) return;
        _refresh -= delta;
        if (!_dirty && _refresh > 0) return;
        if (!_dirty)
        {
            _refresh = 1.0;
            RefreshLive();
            return;
        }

        _dirty = false;
        _refresh = 1.0;
        Rebuild();
    }

    private static string Percent(double factor) => $"{factor * 100:0}%";

    private static string When(double totalMinutes)
    {
        int day = (int)(totalMinutes / GameClock.MinutesPerDay);
        int minute = (int)(totalMinutes % GameClock.MinutesPerDay);
        return $"{GameClock.StartDate.AddDays(day).ToString("ddd d MMM", System.Globalization.CultureInfo.InvariantCulture)} {minute / 60:00}:{minute % 60:00}";
    }

    private static string DayText(int day) => GameClock.StartDate.AddDays(day).ToString("ddd d MMM", System.Globalization.CultureInfo.InvariantCulture);

    private void Rebuild()
    {
        MarketSystem m = _sim.Market;
        ProductCatalog catalog = _sim.Registry.Products;

        _departments.Clear();
        TreeItem root = _departments.CreateItem();
        for (int d = 0; d < catalog.Departments.Count; d++)
        {
            int s = m.EffectiveSupplier(d);
            SupplierDef def = SupplierDef.All[s];
            TreeItem row = _departments.CreateItem(root);
            row.SetMetadata(0, d);
            row.SetText(0, catalog.Departments[d].Name);
            double level = m.PriceLevel(d);
            row.SetText(1, Percent(level));
            row.SetCustomColor(1, level > 1.08 ? new Color("#ff7b6b") : level < 0.95 ? new Color("#c8f0c8") : new Color(1, 1, 1));
            row.SetText(2, def.Name + (m.HasContract(s) ? "  (contract)" : "") + (s != m.PreferredSupplier(d) ? "  (standing in)" : ""));
            row.SetText(3, Percent(level * m.SupplierFactor(s)));
            row.SetText(4, def.LeadText);
            row.SetText(5, Finance.Format(m.DeliveryFee(s)));
            row.SetText(6, def.MinimumOrderPence == 0 ? "None" : Finance.Format(def.MinimumOrderPence));
            if (d == _department) row.Select(0);
        }

        _suppliers.Clear();
        TreeItem suppliers = _suppliers.CreateItem();
        for (int s = 0; s < SupplierDef.All.Count; s++)
        {
            SupplierDef def = SupplierDef.All[s];
            TreeItem row = _suppliers.CreateItem(suppliers);
            row.SetMetadata(0, s);
            row.SetText(0, def.Name);
            row.SetTooltipText(0, def.Blurb + (def.Departments.Length == 0 ? " Sells everything." : ""));
            row.SetText(1, Percent(m.SupplierFactor(s)));
            row.SetText(2, def.LeadText);
            row.SetText(3, Finance.Format(m.DeliveryFee(s)));
            row.SetText(4, def.MinimumOrderPence == 0 ? "None" : Finance.Format(def.MinimumOrderPence));
            row.SetText(5, Percent(def.Reliability));
            row.SetText(6, StaffStars(def.Quality));
            row.SetText(7, m.IsClosed(s) ? $"Not trading until {DayText(m.ContractOrClosedUntil(s, closed: true) + 1)}"
                : m.HasContract(s) ? $"Until {DayText(m.ContractUntilDay(s))}" : "None");
            if (m.IsClosed(s)) row.SetCustomColor(0, new Color("#ff7b6b"));
            if (s == _supplier) row.Select(0);
        }

        _events.Clear();
        TreeItem events = _events.CreateItem();
        foreach (ActiveEvent e in m.Events)
        {
            if (e.Def.Text.Length == 0) continue;
            TreeItem row = _events.CreateItem(events);
            row.SetText(0, e.Def.Title);
            row.SetText(1, e.Def.Text);
            row.SetText(2, DayText(e.EndDay));
        }

        if (events.GetChildCount() == 0) _events.CreateItem(events).SetText(1, "Nothing out of the ordinary. Prices still drift a little every day.");

        _news.Clear();
        TreeItem news = _news.CreateItem();
        for (int i = m.News.Count - 1; i >= 0; i--)
        {
            TreeItem row = _news.CreateItem(news);
            row.SetText(0, DayText(m.News[i].Day));
            row.SetText(1, m.News[i].Text);
            row.SetTooltipText(1, m.News[i].Text);
            if (m.News[i].Bad) row.SetCustomColor(1, new Color("#ffb4a8"));
        }

        _competitors.Clear();
        TreeItem rivals = _competitors.CreateItem();
        foreach (Competitor c in m.Competitors)
        {
            TreeItem row = _competitors.CreateItem(rivals);
            row.SetText(0, c.Name);
            row.SetText(1, c.Blurb);
            row.SetText(2, $"{Percent(c.PriceIndex)} of recommended");
            row.SetText(3, StaffStars(c.Quality));
            row.SetText(4, c.CampaignUntilDay >= _sim.Clock.Day ? $"Price cuts until {DayText(c.CampaignUntilDay)}" : "");
        }

        _instant.SetPressedNoSignal(m.InstantDeliveries);
        RefreshChoice();
        RefreshLive();
    }

    private static string StaffStars(double value)
    {
        int n = Math.Clamp((int)Math.Round(value * 5), 0, 5);
        return new string('★', n) + new string('☆', 5 - n);
    }

    private void RefreshChoice()
    {
        _choice.Clear();
        _choiceSuppliers.Clear();
        if (_department < 0)
        {
            _chosen.Text = "Select a department to change its supplier";
            _choice.Disabled = true;
            return;
        }

        MarketSystem m = _sim.Market;
        _chosen.Text = $"{_sim.Registry.Products.Departments[_department].Name} is supplied by";
        _choice.Disabled = false;
        for (int s = 0; s < SupplierDef.All.Count; s++)
        {
            if (!m.CanSupply(s, _department) || m.IsClosed(s)) continue;
            _choiceSuppliers.Add(s);
            _choice.AddItem($"{SupplierDef.All[s].Name}   {Percent(m.SupplierFactor(s))}   {SupplierDef.All[s].LeadText.ToLowerInvariant()}");
            if (s == m.PreferredSupplier(_department)) _choice.Select(_choiceSuppliers.Count - 1);
        }
    }

    private void RefreshLive()
    {
        MarketSystem m = _sim.Market;
        ProductCatalog catalog = _sim.Registry.Products;
        _deliveries.Clear();
        TreeItem root = _deliveries.CreateItem();
        int due = 0;
        for (int i = m.Deliveries.Count - 1; i >= 0; i--)
        {
            Delivery d = m.Deliveries[i];
            SupplierDef def = SupplierDef.All[d.Supplier];
            TreeItem row = _deliveries.CreateItem(root);
            row.SetText(0, def.Name);
            row.SetText(1, When(d.OrderedAt));
            row.SetText(2, d.Status == DeliveryStatus.Arrived ? When(d.ArrivedAt) : When(d.DueAt));
            row.SetText(3, d.Cases.ToString());
            row.SetText(4, Finance.Format(d.GoodsPence));
            row.SetText(5, Finance.Format(d.FeePence + (d.SmallOrder ? SupplierDef.SmallOrderChargePence : 0)));
            string status = d.Status switch
            {
                DeliveryStatus.Arrived => "Delivered" + (d.Short ? ", short" : "") + (d.Late ? ", a day late" : "") + (d.SmallOrder ? ", small-order charge" : ""),
                DeliveryStatus.Cancelled => "Cancelled and refunded",
                _ => d.Late ? "Running a day late" : m.OpenDelivery(d.Supplier) == d ? "Open: orders today join this lorry" : "On its way",
            };
            if (d.Status == DeliveryStatus.Ordered)
            {
                due++;
                if (d.GoodsPence < def.MinimumOrderPence)
                    status += $"  (under the {Finance.Format(def.MinimumOrderPence)} minimum: {Finance.Format(SupplierDef.SmallOrderChargePence)} extra)";
            }

            row.SetText(6, status);
            row.SetTooltipText(6, status);
            var lines = new System.Text.StringBuilder();
            foreach (DeliveryLine l in d.Lines) lines.Append($"{l.Cases} × {catalog[l.Product].DisplayName}\n");
            row.SetTooltipText(0, lines.ToString().TrimEnd());
        }

        int waiting = _sim.Stock.TotalGoodsInUnits;
        _waiting.Text = waiting > 0
            ? $"{waiting} units are waiting at the delivery point to be put away. Warehouse assistants do this, or shelf stackers when they have nothing to fill."
            : m.InstantDeliveries ? "Instant deliveries are on: orders go straight into the warehouse." : "Nothing is waiting at the delivery point.";
        double footfall = _sim.Customers.DemandFactor;
        _position.Text = $"Your prices are {Percent(m.PlayerPriceIndex)} of recommended prices and your reputation is {_sim.Customers.Reputation:0}. " +
                         $"You have about {Percent(m.MarketShare)} of local grocery shoppers. " +
                         $"Prices, events and competitors are {(footfall >= 1 ? "adding" : "costing you")} {Percent(Math.Abs(footfall - 1))} of your footfall.";
        _summary.Text = $"{due} {(due == 1 ? "delivery" : "deliveries")} on the way   {m.Events.Count} {(m.Events.Count == 1 ? "event" : "events")} in the trade   Share of local shoppers {Percent(m.MarketShare)}   Inflation since opening {(m.Inflation - 1) * 100:0.0}%";
    }

    private void Say(string text, bool isError)
    {
        _message.Text = text;
        _message.AddThemeColorOverride("font_color", isError ? new Color("#ff7b6b") : new Color("#c8f0c8"));
    }
}
