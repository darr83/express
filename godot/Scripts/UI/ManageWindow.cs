using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Customers;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Operations;
using SupermarketTycoon.Core.Products;
using SupermarketTycoon.Core.Stock;
using SupermarketTycoon.Core.Time;
using CalendarDay = SupermarketTycoon.Core.Time.CalendarDay;

namespace SupermarketTycoon.UI;

/// <summary>
/// The management screen: what needs attention, opening hours and the trading calendar, offers and how
/// each product is selling, advertising and the loyalty card, and research.
/// </summary>
public partial class ManageWindow : PanelContainer
{
    private static readonly Promotion[] Offers =
    {
        Promotion.None, Promotion.TenOff, Promotion.QuarterOff, Promotion.Clearance, Promotion.ThreeForTwo,
        Promotion.BuyOneGetOneFree, Promotion.LoyaltyPrice,
    };

    private Simulation _sim = null!;
    private TabContainer _tabs = null!;
    private Label _summary = null!;
    private Label _message = null!;

    // attention
    private Tree _alerts = null!;
    private Tree _broken = null!;
    private CheckBox _breakdowns = null!;
    private CheckBox _shoplifting = null!;
    private int _brokenId;

    // hours
    private readonly SpinBox[] _hours = new SpinBox[4];
    private CheckBox _sundayRules = null!;
    private Label _today = null!;
    private Label _law = null!;
    private Tree _calendar = null!;
    private bool _settingHours;
    private int _calendarDay = -1;

    // offers
    private Tree _products = null!;
    private OptionButton _offer = null!;
    private Label _offerFor = null!;
    private int _product = -1;

    // marketing
    private Tree _campaigns = null!;
    private CheckBox _loyalty = null!;
    private Label _members = null!;
    private int _campaign = -1;

    // research
    private Tree _research = null!;
    private Label _researchNow = null!;
    private int _project = -1;

    // home delivery
    private CheckBox _homeOn = null!;
    private Label _homeNow = null!;
    private Tree _orders = null!;

    private double _refresh;

    public void Setup()
    {
        Visible = false;
        AnchorLeft = AnchorRight = AnchorTop = AnchorBottom = 0.5f;
        OffsetLeft = -640;
        OffsetRight = 640;
        OffsetTop = -350;
        OffsetBottom = 400;
        AddThemeStyleboxOverride("panel", UIRoot.SolidPanel());

        MarginContainer margin = UIRoot.Margin(14, 10);
        AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        margin.AddChild(column);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 16);
        column.AddChild(header);
        var title = new Label { Text = "Manage" };
        title.AddThemeFontSizeOverride("font_size", 20);
        header.AddChild(title);
        _summary = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, Modulate = new Color(1, 1, 1, 0.8f), ClipText = true };
        header.AddChild(_summary);
        header.AddChild(UIRoot.MakeButton("Close", "Close the management screen", () => Visible = false));

        _tabs = new TabContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddChild(_tabs);
        BuildAttention();
        BuildHours();
        BuildOffers();
        BuildMarketing();
        BuildResearch();
        BuildHomeDelivery();

        _message = new Label();
        column.AddChild(_message);
    }

    // ---------------------------------------------------------------------------------------------
    // Building the tabs
    // ---------------------------------------------------------------------------------------------

    private void BuildAttention()
    {
        var page = new VBoxContainer { Name = "Needs attention" };
        page.AddThemeConstantOverride("separation", 6);
        _tabs.AddChild(page);
        page.AddChild(StaffWindow.Heading("Needs attention now"));
        _alerts = StaffWindow.MakeTree(new[] { "" }, new[] { 0 }, 0);
        _alerts.ColumnTitlesVisible = false;
        _alerts.CustomMinimumSize = new Vector2(0, 230);
        page.AddChild(_alerts);

        page.AddChild(StaffWindow.Heading("Broken equipment"));
        _broken = StaffWindow.MakeTree(new[] { "Equipment", "Broke down", "Being mended by", "Stock" }, new[] { 300, 170, 0, 260 }, 2);
        _broken.SizeFlagsVertical = SizeFlags.ExpandFill;
        _broken.ItemSelected += () => _brokenId = _broken.GetSelected()?.GetMetadata(0).AsInt32() ?? 0;
        page.AddChild(_broken);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        page.AddChild(row);
        row.AddChild(UIRoot.MakeButton($"Call an engineer ({Finance.Format(MaintenanceSystem.EngineerFeePence)})",
            "An outside engineer mends the selected equipment in about two hours. A maintenance technician on your own staff does it for nothing.", () =>
            {
                if (_brokenId == 0 || !_sim.Maintenance.IsBroken(_brokenId))
                {
                    Say("Select the broken equipment first", true);
                    return;
                }

                bool ok = _sim.Maintenance.CallEngineer(_brokenId);
                Say(ok ? "An engineer is on the way" : "No engineer booked: one is already coming, or there is not the money", !ok);
                RefreshAttention();
            }));
        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _breakdowns = new CheckBox { Text = "Sandbox: equipment breaks down", FocusMode = FocusModeEnum.None, TooltipText = "Tills, fridges, freezers and ovens fail now and then. Refrigeration left broken for three hours spoils its stock." };
        _breakdowns.Toggled += on => _sim.Maintenance.Disabled = !on;
        row.AddChild(_breakdowns);
        _shoplifting = new CheckBox { Text = "Sandbox: shoplifting", FocusMode = FocusModeEnum.None, TooltipText = "A few customers walk out without paying. A security guard stops most of them." };
        _shoplifting.Toggled += on =>
        {
            _sim.Shoplifting = on;
            _sim.ApplyModifiers();
        };
        row.AddChild(_shoplifting);
    }

    private void BuildHours()
    {
        var page = new VBoxContainer { Name = "Opening hours" };
        page.AddThemeConstantOverride("separation", 8);
        _tabs.AddChild(page);
        _today = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        page.AddChild(_today);

        var grid = new GridContainer { Columns = 5 };
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 6);
        page.AddChild(grid);
        string[] rows = { "Monday to Saturday", "Sunday" };
        for (int r = 0; r < 2; r++)
        {
            grid.AddChild(new Label { Text = rows[r], CustomMinimumSize = new Vector2(190, 0) });
            grid.AddChild(new Label { Text = "opens at" });
            _hours[r * 2] = HourBox(r == 0 ? "The hour the doors open" : "The hour the doors open on Sunday");
            grid.AddChild(_hours[r * 2]);
            grid.AddChild(new Label { Text = "closes at" });
            _hours[r * 2 + 1] = HourBox(r == 0 ? "The hour the doors close (24 is midnight)" : "The hour the doors close on Sunday");
            grid.AddChild(_hours[r * 2 + 1]);
        }

        _sundayRules = new CheckBox
        {
            Text = "Sunday trading rules", FocusMode = FocusModeEnum.None,
            TooltipText = $"Stores with more than {CustomerSystem.LargeStoreTiles} m² of floor may open for six hours on a Sunday, between 10:00 and 18:00, and must close on Easter Sunday and Christmas Day.",
        };
        _sundayRules.Toggled += on =>
        {
            if (_settingHours) return;
            _sim.Customers.SundayTradingRules = on;
            _sim.Customers.ApplySundayLaw();
            ShowHours();
        };
        page.AddChild(_sundayRules);
        _law = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1, 1, 1, 0.8f) };
        page.AddChild(_law);

        page.AddChild(StaffWindow.Heading("The weeks ahead"));
        _calendar = StaffWindow.MakeTree(new[] { "Date", "Occasion", "Customers", "Opening" }, new[] { 170, 0, 150, 330 }, 1);
        _calendar.SizeFlagsVertical = SizeFlags.ExpandFill;
        page.AddChild(_calendar);
    }

    private SpinBox HourBox(string tip)
    {
        var box = new SpinBox { MinValue = 0, MaxValue = 24, Step = 1, TooltipText = tip, CustomMinimumSize = new Vector2(110, 0) };
        box.GetLineEdit().FocusMode = FocusModeEnum.Click;
        box.ValueChanged += _ =>
        {
            if (_settingHours) return;
            _sim.Customers.SetHours((int)_hours[0].Value * 60, (int)_hours[1].Value * 60, (int)_hours[2].Value * 60, (int)_hours[3].Value * 60);
            ShowHours();
            box.GetLineEdit().ReleaseFocus();
        };
        return box;
    }

    private void BuildOffers()
    {
        var page = new VBoxContainer { Name = "Offers and sales" };
        page.AddThemeConstantOverride("separation", 6);
        _tabs.AddChild(page);
        page.AddChild(new Label
        {
            Text = "Everything on your shelves: products on offer first, then best sellers. Offers bring more people to a product; the margin shows what is left after the discount.",
            Modulate = new Color(1, 1, 1, 0.8f), AutowrapMode = TextServer.AutowrapMode.WordSmart,
        });
        _products = StaffWindow.MakeTree(new[] { "Product", "Department", "Cost", "Price", "RRP", "Offer", "Customers pay", "Margin", "Sold today", "Last 7 days", "Profit, 7 days" },
            new[] { 0, 140, 62, 62, 62, 170, 120, 64, 84, 88, 100 }, 0);
        _products.SizeFlagsVertical = SizeFlags.ExpandFill;
        _products.ItemSelected += () =>
        {
            _product = _products.GetSelected()?.GetMetadata(0).AsInt32() ?? -1;
            ShowOfferChoice();
        };
        page.AddChild(_products);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        page.AddChild(row);
        _offerFor = new Label { Text = "Select a product to put it on offer", CustomMinimumSize = new Vector2(380, 0), ClipText = true };
        row.AddChild(_offerFor);
        _offer = new OptionButton { FocusMode = FocusModeEnum.None, Disabled = true, TooltipText = "The offer on the selected product", CustomMinimumSize = new Vector2(260, 0) };
        foreach (Promotion p in Offers) _offer.AddItem(PromotionInfo.Name(p));
        _offer.ItemSelected += index =>
        {
            if (_product < 0) return;
            _sim.Stock.SetPromotion(_product, Offers[(int)index]);
            Say(Offers[(int)index] == Promotion.None ? $"{_sim.Registry.Products[_product].DisplayName} is back at its usual price"
                : $"{_sim.Registry.Products[_product].DisplayName}: {PromotionInfo.Name(Offers[(int)index]).ToLowerInvariant()}", false);
            RefreshOffers();
        };
        row.AddChild(_offer);
        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        row.AddChild(UIRoot.MakeButton("End every offer", "Put everything back to its usual price", () =>
        {
            for (int i = 0; i < _sim.Registry.Products.Count; i++) _sim.Stock.SetPromotion(i, Promotion.None);
            Say("All offers have ended", false);
            RefreshOffers();
        }));
    }

    private void BuildMarketing()
    {
        var page = new VBoxContainer { Name = "Marketing" };
        page.AddThemeConstantOverride("separation", 6);
        _tabs.AddChild(page);
        page.AddChild(StaffWindow.Heading("Advertising"));
        _campaigns = StaffWindow.MakeTree(new[] { "Campaign", "What it does", "Cost", "Runs for", "Extra customers", "Status" }, new[] { 190, 0, 90, 90, 130, 200 }, 1);
        _campaigns.CustomMinimumSize = new Vector2(0, 200);
        _campaigns.ItemSelected += () => _campaign = _campaigns.GetSelected()?.GetMetadata(0).AsInt32() ?? -1;
        page.AddChild(_campaigns);
        var row = new HBoxContainer();
        page.AddChild(row);
        row.AddChild(UIRoot.MakeButton("Start the selected campaign", "Pays for the campaign now. It starts bringing people in at once. One of each kind can run at a time.", () =>
        {
            if (_campaign < 0)
            {
                Say("Select a campaign first", true);
                return;
            }

            CampaignDef def = CampaignDef.All[_campaign];
            bool ok = _sim.Marketing.Start(def);
            Say(ok ? $"{def.Name} has started" : "Not started: it is already running, or there is not the money", !ok);
            RefreshMarketing();
        }));

        page.AddChild(new HSeparator());
        page.AddChild(StaffWindow.Heading("Loyalty card"));
        _loyalty = new CheckBox
        {
            Text = "Run a loyalty card scheme", FocusMode = FocusModeEnum.None,
            TooltipText = $"Card holders earn {MarketingSystem.PointsRate * 100:0}% of what they spend back in points, which comes off your takings. They visit more often and can be given loyalty prices.",
        };
        _loyalty.Toggled += on =>
        {
            if (_sim.Marketing.LoyaltyScheme == on) return;
            _sim.Marketing.SetLoyaltyScheme(on);
            Say(on ? "The loyalty card has launched" : "The loyalty card has ended and its members are gone", false);
            RefreshMarketing();
        };
        page.AddChild(_loyalty);
        _members = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        page.AddChild(_members);
    }

    private void BuildResearch()
    {
        var page = new VBoxContainer { Name = "Research" };
        page.AddThemeConstantOverride("separation", 6);
        _tabs.AddChild(page);
        _researchNow = new Label();
        page.AddChild(_researchNow);
        _research = StaffWindow.MakeTree(new[] { "Project", "What it gives you", "Cost", "Takes", "Status" }, new[] { 220, 0, 90, 90, 170 }, 1);
        _research.SizeFlagsVertical = SizeFlags.ExpandFill;
        _research.ItemSelected += () => _project = _research.GetSelected()?.GetMetadata(0).AsInt32() ?? -1;
        page.AddChild(_research);
        var row = new HBoxContainer();
        page.AddChild(row);
        row.AddChild(UIRoot.MakeButton("Start the selected project", "Pays for the project now. One project runs at a time and its benefit is permanent.", () =>
        {
            if (_project < 0)
            {
                Say("Select a project first", true);
                return;
            }

            ResearchDef def = ResearchDef.All[_project];
            bool ok = _sim.Research.Start(def);
            Say(ok ? $"Work has started on {def.Name.ToLowerInvariant()}"
                : _sim.Research.Has(def.Id) ? "That is already done" : _sim.Research.Current is not null ? "One project at a time: wait for the current one to finish" : "There is not the money", !ok);
            RefreshResearch();
        }));
    }

    private void BuildHomeDelivery()
    {
        var page = new VBoxContainer { Name = "Home delivery" };
        page.AddThemeConstantOverride("separation", 6);
        _tabs.AddChild(page);
        _homeOn = new CheckBox
        {
            Text = "Take online orders for home delivery", FocusMode = FocusModeEnum.None,
            TooltipText = $"People order online while the store is open. A delivery driver picks each order from your shelves and takes it out; you are paid for the goods plus {Finance.FormatPrice(HomeDeliverySystem.DeliveryFeePence)} when it arrives. Orders still waiting at midnight are missed.",
        };
        _homeOn.Toggled += on =>
        {
            if (_sim.HomeDelivery.Enabled == on) return;
            _sim.HomeDelivery.Enabled = on;
            Say(on ? "Home delivery is on. Hire a delivery driver on the Staff screen if you have not already." : "Home delivery is off. Orders already taken will still be delivered.", false);
            RefreshHome();
        };
        page.AddChild(_homeOn);
        _homeNow = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        page.AddChild(_homeNow);
        page.AddChild(StaffWindow.Heading("Orders"));
        _orders = StaffWindow.MakeTree(new[] { "Order", "Placed", "Items wanted", "Items picked", "Value", "Status" }, new[] { 90, 170, 130, 130, 110, 0 }, 5);
        _orders.SizeFlagsVertical = SizeFlags.ExpandFill;
        page.AddChild(_orders);
    }

    private void RefreshHome()
    {
        HomeDeliverySystem home = _sim.HomeDelivery;
        _homeOn.SetPressedNoSignal(home.Enabled);
        int drivers = 0, out_ = 0;
        foreach (Core.Staff.Employee e in _sim.Staff.Employees)
        {
            if (e.Role != Core.Staff.StaffRole.Driver) continue;
            drivers++;
            if (e.Away) out_++;
        }

        _homeNow.Text = $"{drivers} {(drivers == 1 ? "driver" : "drivers")} on the books, {out_} out on a round. {home.WaitingCount} {(home.WaitingCount == 1 ? "order" : "orders")} waiting. " +
                        $"Today: {home.DeliveredToday} delivered for {Finance.Format(home.TakingsTodayPence)}, {home.MissedToday} missed. {home.DeliveredEver} delivered since you began." +
                        (home.Enabled && drivers == 0 ? " There is nobody to deliver: hire a delivery driver." : "");
        _orders.Clear();
        TreeItem root = _orders.CreateItem();
        for (int i = home.Orders.Count - 1; i >= 0; i--)
        {
            OnlineOrder o = home.Orders[i];
            TreeItem row = _orders.CreateItem(root);
            row.SetText(0, $"No. {o.Id}");
            int day = (int)(o.PlacedAt / GameClock.MinutesPerDay), minute = (int)(o.PlacedAt % GameClock.MinutesPerDay);
            row.SetText(1, $"{DayText(day)} {minute / 60:00}:{minute % 60:00}");
            row.SetText(2, o.UnitsWanted.ToString());
            row.SetText(3, o.Status == OnlineOrderStatus.Waiting ? "" : o.UnitsPicked.ToString());
            row.SetText(4, o.Status == OnlineOrderStatus.Waiting ? "" : Finance.Format(o.ValuePence));
            string who = _sim.Staff.Find(o.DriverId)?.Name ?? "a driver";
            row.SetText(5, o.Status switch
            {
                OnlineOrderStatus.Waiting => "Waiting for a driver",
                OnlineOrderStatus.Picking => $"Being picked by {who}",
                OnlineOrderStatus.OutForDelivery => $"Out for delivery with {who}",
                OnlineOrderStatus.Delivered => o.UnitsPicked < o.UnitsWanted ? "Delivered with items missing" : "Delivered",
                _ => "Missed",
            });
            row.SetCustomColor(5, o.Status switch
            {
                OnlineOrderStatus.Delivered => new Color("#c8f0c8"),
                OnlineOrderStatus.Missed => new Color("#ff7b6b"),
                _ => new Color("#ffd866"),
            });
        }

        if (root.GetChildCount() == 0) _orders.CreateItem(root).SetText(5, home.Enabled ? "No orders yet. They come in while the store is open." : "Home delivery is switched off.");
    }

    // ---------------------------------------------------------------------------------------------
    // Showing the simulation
    // ---------------------------------------------------------------------------------------------

    public void Bind(Simulation sim)
    {
        _sim = sim;
        _product = -1;
        _campaign = -1;
        _project = -1;
        _brokenId = 0;
        _calendarDay = -1;
        if (Visible) RefreshAll();
    }

    /// <summary>Opens the screen, optionally on a named tab (0 attention, 1 hours, 2 offers, 3 marketing, 4 research, 5 home delivery).</summary>
    public void Open(int tab = -1)
    {
        Visible = true;
        if (tab >= 0) _tabs.CurrentTab = tab;
        Say("", false);
        RefreshAll();
    }

    public override void _Process(double delta)
    {
        if (!Visible || _sim is null) return;
        _refresh -= delta;
        if (_refresh > 0) return;
        RefreshAll();
    }

    private void RefreshAll()
    {
        _refresh = 1.0;
        RefreshAttention();
        ShowHours();
        RefreshOffers();
        RefreshMarketing();
        RefreshResearch();
        RefreshHome();
        int offers = _sim.Stock.PromotionCount;
        _summary.Text = $"{_sim.Alerts().Count} needing attention   {offers} {(offers == 1 ? "offer" : "offers")} running   " +
                        $"{_sim.Marketing.Campaigns.Count} {(_sim.Marketing.Campaigns.Count == 1 ? "campaign" : "campaigns")}   " +
                        (_sim.Marketing.LoyaltyScheme ? $"{_sim.Marketing.Members} card holders   " : "") +
                        (_sim.Research.Current is { } r ? $"Researching {r.Name.ToLowerInvariant()}" : "");
    }

    private static string DayText(int day) => GameClock.StartDate.AddDays(day).ToString("ddd d MMM", CultureInfo.InvariantCulture);

    private static string Percent(double share) => $"{share * 100:0}%";

    private void RefreshAttention()
    {
        _alerts.Clear();
        TreeItem root = _alerts.CreateItem();
        List<string> alerts = _sim.Alerts();
        foreach (string a in alerts)
        {
            TreeItem row = _alerts.CreateItem(root);
            row.SetText(0, a);
            row.SetCustomColor(0, new Color("#ffd866"));
        }

        if (alerts.Count == 0) _alerts.CreateItem(root).SetText(0, "Nothing needs you at the moment.");

        _broken.Clear();
        TreeItem broken = _broken.CreateItem();
        foreach (Breakdown b in _sim.Maintenance.Broken.Values)
        {
            if (!_sim.Building.Objects.TryGetValue(b.ObjectId, out Core.Building.PlacedObject? o)) continue;
            var def = _sim.Building.DefOf(o);
            TreeItem row = _broken.CreateItem(broken);
            row.SetMetadata(0, b.ObjectId);
            row.SetText(0, def.DisplayName);
            int day = (int)(b.Since / GameClock.MinutesPerDay), minute = (int)(b.Since % GameClock.MinutesPerDay);
            row.SetText(1, $"{DayText(day)} {minute / 60:00}:{minute % 60:00}");
            row.SetText(2, b.EngineerDueAt >= 0 ? $"An engineer, due in {Math.Max(0, b.EngineerDueAt - _sim.Clock.TotalMinutes):0} minutes"
                : b.TechnicianId != 0 ? (_sim.Staff.Find(b.TechnicianId)?.Name ?? "Your technician") : "Nobody yet");
            bool cold = def.Temperature != Core.Definitions.TemperatureClass.Ambient;
            row.SetText(3, !cold ? "" : b.Spoiled ? "Spoiled and thrown away" : $"Spoils in {Math.Max(0, MaintenanceSystem.SpoilAfterMinutes - (_sim.Clock.TotalMinutes - b.Since)):0} minutes");
            if (cold) row.SetCustomColor(3, new Color("#ff7b6b"));
            if (b.ObjectId == _brokenId) row.Select(0);
        }

        if (broken.GetChildCount() == 0) _broken.CreateItem(broken).SetText(0, "Everything is working.");
        _breakdowns.SetPressedNoSignal(!_sim.Maintenance.Disabled);
        _shoplifting.SetPressedNoSignal(_sim.Shoplifting);
    }

    private void ShowHours()
    {
        CustomerSystem c = _sim.Customers;
        _settingHours = true;
        _hours[0].Value = c.OpensAt / 60;
        _hours[1].Value = c.ClosesAt / 60;
        _hours[2].Value = c.SundayOpensAt / 60;
        _hours[3].Value = c.SundayClosesAt / 60;
        _sundayRules.SetPressedNoSignal(c.SundayTradingRules);
        _settingHours = false;

        CalendarDay day = Core.Time.Calendar.For(_sim.Clock.Date);
        _today.Text = $"Today is {_sim.Clock.DateText}" + (day.IsSpecial ? $": {day.Name}. " : ". ") +
                      (c.ClosedByLawToday ? "The store must stay closed today." : day.DemandFactor > 1.02 ? $"Expect about {Percent(day.DemandFactor - 1)} more customers than usual."
                          : day.DemandFactor < 0.98 ? $"Expect about {Percent(1 - day.DemandFactor)} fewer customers than usual." : "An ordinary day's trade.");
        _law.Text = !c.SundayTradingRules ? "Sunday trading rules are off: open whenever you like."
            : c.IsLargeStore ? $"This is a large store (over {CustomerSystem.LargeStoreTiles} m² of floor): Sunday opening is limited to six hours between 10:00 and 18:00, and it closes on Easter Sunday and Christmas Day."
            : $"This is a small store ({CustomerSystem.LargeStoreTiles} m² of floor or less), so it may open all day on Sunday and on every day of the year.";

        if (_calendarDay == _sim.Clock.Day) return;
        _calendarDay = _sim.Clock.Day;
        _calendar.Clear();
        TreeItem root = _calendar.CreateItem();
        for (int ahead = 0; ahead < 120 && root.GetChildCount() < 14; ahead++)
        {
            DateOnly date = _sim.Clock.Date.AddDays(ahead);
            CalendarDay d = Core.Time.Calendar.For(date);
            if (!d.IsSpecial) continue;
            TreeItem row = _calendar.CreateItem(root);
            row.SetText(0, date.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture));
            row.SetText(1, d.Name);
            row.SetText(2, d.DemandFactor >= 1 ? $"+{Percent(d.DemandFactor - 1)}" : $"-{Percent(1 - d.DemandFactor)}");
            row.SetCustomColor(2, d.DemandFactor >= 1 ? new Color("#c8f0c8") : new Color("#ffb4a8"));
            row.SetText(3, d.LargeStoresClosed ? "Large stores must close" : "");
        }
    }

    private void RefreshOffers()
    {
        ProductCatalog catalog = _sim.Registry.Products;
        StoreStock stock = _sim.Stock;
        var ranged = new List<int>();
        for (int i = 0; i < catalog.Count; i++)
            if (stock.IsRanged(i)) ranged.Add(i);
        ranged.Sort((a, b) =>
        {
            int byOffer = (stock.PromotionOn(a) == Promotion.None).CompareTo(stock.PromotionOn(b) == Promotion.None);
            if (byOffer != 0) return byOffer;
            int byWeek = stock.SoldThisWeek(b).CompareTo(stock.SoldThisWeek(a));
            return byWeek != 0 ? byWeek : a.CompareTo(b);
        });

        // Rows are reused while the list is the same length, so the scroll position and selection stay put.
        TreeItem? root = _products.GetRoot();
        if (root is null || root.GetChildCount() != Math.Max(1, ranged.Count))
        {
            _products.Clear();
            root = _products.CreateItem();
            for (int i = 0; i < Math.Max(1, ranged.Count); i++) _products.CreateItem(root);
        }

        TreeItem? row = root.GetFirstChild();
        if (ranged.Count == 0 && row is not null)
        {
            row.SetMetadata(0, -1);
            row.SetText(0, "Nothing is on the shelves yet. Select a fixture in the store and give its shelves products.");
            for (int col = 1; col < 11; col++) row.SetText(col, "");
            return;
        }

        foreach (int p in ranged)
        {
            if (row is null) break;
            ProductDef def = catalog[p];
            Promotion offer = stock.PromotionOn(p);
            long price = stock.RetailPrice(p), pays = stock.SellingPrice(p, offer == Promotion.LoyaltyPrice), cost = stock.CostPrice(p);
            // What a unit brings in on average once free units are counted.
            double perUnit = offer switch
            {
                Promotion.BuyOneGetOneFree => price / 2.0,
                Promotion.ThreeForTwo => price * 2.0 / 3.0,
                _ => pays,
            };
            double margin = perUnit <= 0 ? 0 : 1.0 - cost / perUnit;
            row.SetMetadata(0, p);
            row.SetText(0, def.DisplayName);
            row.SetText(1, catalog.Departments[def.Department].Name);
            row.SetText(2, Finance.FormatPrice(cost));
            row.SetText(3, Finance.FormatPrice(price));
            row.SetText(4, Finance.FormatPrice(def.RrpPence));
            row.SetText(5, offer == Promotion.None ? "" : PromotionInfo.Name(offer));
            row.SetCustomColor(5, new Color("#ffd866"));
            row.SetText(6, offer switch
            {
                Promotion.None => "",
                Promotion.BuyOneGetOneFree or Promotion.ThreeForTwo => $"{Finance.FormatPrice((long)Math.Round(perUnit))} each",
                Promotion.LoyaltyPrice => $"{Finance.FormatPrice(pays)} with card",
                _ => Finance.FormatPrice(pays),
            });
            row.SetText(7, Percent(margin));
            row.SetCustomColor(7, margin < 0 ? new Color("#ff7b6b") : margin < 0.12 ? new Color("#ffd866") : new Color("#c8f0c8"));
            row.SetText(8, stock.SoldToday(p).ToString());
            row.SetText(9, stock.SoldThisWeek(p).ToString());
            row.SetText(10, Finance.Format((long)Math.Round(stock.SoldThisWeek(p) * (perUnit - cost))));
            if (p == _product && !row.IsSelected(0)) row.Select(0);
            else if (p != _product && row.IsSelected(0)) row.Deselect(0);
            row = row.GetNext();
        }

        ShowOfferChoice();
    }

    private void ShowOfferChoice()
    {
        if (_product < 0 || !_sim.Stock.IsRanged(_product))
        {
            _product = -1;
            _offerFor.Text = "Select a product to put it on offer";
            _offer.Disabled = true;
            return;
        }

        _offerFor.Text = $"Offer on {_sim.Registry.Products[_product].DisplayName}";
        _offer.Disabled = false;
        _offer.Select(Array.IndexOf(Offers, _sim.Stock.PromotionOn(_product)));
    }

    private void RefreshMarketing()
    {
        MarketingSystem m = _sim.Marketing;
        _campaigns.Clear();
        TreeItem root = _campaigns.CreateItem();
        for (int i = 0; i < CampaignDef.All.Count; i++)
        {
            CampaignDef def = CampaignDef.All[i];
            TreeItem row = _campaigns.CreateItem(root);
            row.SetMetadata(0, i);
            row.SetText(0, def.Name);
            row.SetText(1, def.Blurb);
            row.SetTooltipText(1, def.Blurb);
            row.SetText(2, Finance.Format(def.CostPence));
            row.SetText(3, $"{def.Days} days");
            row.SetText(4, $"about +{Percent(def.Footfall * 1.25)}");
            ActiveCampaign? running = null;
            foreach (ActiveCampaign c in m.Campaigns)
                if (c.Def.Id == def.Id) running = c;
            row.SetText(5, running is null ? "" : $"Running until {DayText(running.EndDay)}");
            row.SetCustomColor(5, new Color("#c8f0c8"));
            if (i == _campaign) row.Select(0);
        }

        _loyalty.SetPressedNoSignal(m.LoyaltyScheme);
        _members.Text = m.LoyaltyScheme
            ? $"{m.Members} card holders. About {Percent(m.CardShare)} of the people coming in carry the card, which is adding {Percent(m.CardShare * 0.15)} to your footfall. " +
              $"Points given away today: {Finance.Format(_sim.Customers.Today.CardSalesPence / 100)}. Advertising and the card together are adding {Percent(m.DemandFactor - 1)} to footfall."
            : $"No scheme is running. Advertising is adding {Percent(m.DemandFactor - 1)} to footfall.";
    }

    private void RefreshResearch()
    {
        ResearchSystem r = _sim.Research;
        _researchNow.Text = r.Current is { } now ? $"Working on {now.Name.ToLowerInvariant()}: {r.DaysLeft} {(r.DaysLeft == 1 ? "day" : "days")} to go."
            : r.Completed.Count == ResearchDef.All.Count ? "Every project is finished." : "Nothing is being worked on. Pick a project to start.";
        _research.Clear();
        TreeItem root = _research.CreateItem();
        for (int i = 0; i < ResearchDef.All.Count; i++)
        {
            ResearchDef def = ResearchDef.All[i];
            TreeItem row = _research.CreateItem(root);
            row.SetMetadata(0, i);
            row.SetText(0, def.Name);
            row.SetText(1, def.Blurb);
            row.SetTooltipText(1, def.Blurb);
            row.SetText(2, Finance.Format(def.CostPence));
            row.SetText(3, $"{def.Days} days");
            bool done = r.Has(def.Id), current = r.Current?.Id == def.Id;
            row.SetText(4, done ? "Done" : current ? $"{r.DaysLeft} {(r.DaysLeft == 1 ? "day" : "days")} to go" : "");
            row.SetCustomColor(4, done ? new Color("#c8f0c8") : new Color("#ffd866"));
            if (i == _project) row.Select(0);
        }
    }

    private void Say(string text, bool isError)
    {
        _message.Text = text;
        _message.AddThemeColorOverride("font_color", isError ? new Color("#ff7b6b") : new Color("#c8f0c8"));
    }
}
