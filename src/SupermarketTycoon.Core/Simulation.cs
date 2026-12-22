using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Construction;
using System;
using SupermarketTycoon.Core.Customers;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Core.Navigation;
using SupermarketTycoon.Core.Operations;
using System.Collections.Generic;
using SupermarketTycoon.Core.Staff;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Stock;
using SupermarketTycoon.Core.Time;

namespace SupermarketTycoon.Core;

/// <summary>Settings chosen when a new game is started.</summary>
public sealed record GameSettings
{
    /// <summary>Plot width along X in metres.</summary>
    public int PlotWidthTiles { get; init; } = 48;

    /// <summary>Plot depth along Z in metres.</summary>
    public int PlotDepthTiles { get; init; } = 32;

    /// <summary>Money in the bank at the start, in pence.</summary>
    public long StartingMoneyPence { get; init; } = 250_000_00;

    /// <summary>Sandbox option: build and buy without limit.</summary>
    public bool UnlimitedMoney { get; init; }

    /// <summary>Sandbox option: building, equipment and land cost nothing.</summary>
    public bool FreeConstruction { get; init; }

    /// <summary>Sandbox option: stock ordered arrives in the warehouse at once.</summary>
    public bool InstantDeliveries { get; init; }

    /// <summary>Sandbox option: turn off to have no shoplifters.</summary>
    public bool Shoplifting { get; init; } = true;

    /// <summary>Sandbox option: turn off to have equipment that never breaks down.</summary>
    public bool Breakdowns { get; init; } = true;

    /// <summary>Sandbox option: turn off to open any hours on a Sunday whatever the size of the store.</summary>
    public bool SundayTradingRules { get; init; } = true;

    /// <summary>Seed for everything random in the game. The same seed and the same actions give the same game.</summary>
    public int Seed { get; init; } = 20270104;
}

/// <summary>
/// The root of all game state and rules. It has no dependency on the game engine: the Godot layer
/// reads from it, listens to its events and sends it commands. Further systems (time, products,
/// customers, staff, economy...) are added here milestone by milestone.
/// </summary>
public sealed class Simulation
{
    public const string GameVersion = "1.0.0";

    public Simulation(DefinitionRegistry registry, GameSettings settings)
        : this(registry, new BuildingModel(registry, settings.PlotWidthTiles, settings.PlotDepthTiles), settings)
    {
    }

    internal Simulation(DefinitionRegistry registry, BuildingModel building, GameSettings? settings = null)
    {
        Settings = settings ?? new GameSettings { PlotWidthTiles = building.WidthTiles, PlotDepthTiles = building.DepthTiles };
        Registry = registry;
        Building = building;
        Clock = new GameClock();
        Finance = new Finance(Settings.StartingMoneyPence, Settings.UnlimitedMoney);
        Construction = new ConstructionSystem(building, Finance) { FreeConstruction = Settings.FreeConstruction };
        Stock = new StoreStock(building, registry.Products, Clock, Finance);
        Nav = new NavGrid(building);
        Customers = new CustomerSystem(building, Nav, Stock, Finance, Clock, Settings.Seed);
        Staff = new StaffSystem(building, Nav, Stock, Finance, Clock, Customers, Settings.Seed);
        Market = new MarketSystem(registry.Products, Stock, Finance, Clock, Customers, Settings.Seed) { InstantDeliveries = Settings.InstantDeliveries };
        Staff.Market = Market;
        Marketing = new MarketingSystem(Finance, Clock, Customers);
        Research = new ResearchSystem(Finance);
        Maintenance = new MaintenanceSystem(building, Stock, Finance, Clock, Customers, Settings.Seed) { Disabled = !Settings.Breakdowns };
        Customers.SundayTradingRules = Settings.SundayTradingRules;
        Shoplifting = Settings.Shoplifting;
        HomeDelivery = new HomeDeliverySystem(Stock, Finance, Clock, Customers, Settings.Seed);
        Wire();
    }

    /// <summary>Connects the systems that affect one another and applies research and settings.</summary>
    private void Wire()
    {
        Staff.Maintenance = Maintenance;
        Staff.HomeDelivery = HomeDelivery;
        Stock.MadeInStore = p => Staff.BakeryRunning && StaffSystem.IsBakedInStore(Registry.Products, Registry.Products[p]);
        Customers.Paid += (c, _) => Marketing.OnPaid(c);
        Market.ExternalDemand = () => Marketing.DemandFactor * Time.Calendar.For(Clock.Date).DemandFactor;
        Marketing.Changed += Market.RefreshDemand;
        Research.Finished += _ => ApplyModifiers();
        Staff.TeamChanged += ApplyModifiers;
        Clock.DayStarted += OnDayStarted;
        ApplyModifiers();
    }

    /// <summary>Sandbox option: shoplifters exist.</summary>
    public bool Shoplifting { get; set; }

    /// <summary>Pushes research, settings and staffing into the numbers the other systems read.</summary>
    public void ApplyModifiers()
    {
        Customers.TheftChance = Shoplifting ? 0.012 * (Research.Has("loss_prevention") ? 0.6 : 1.0) : 0.0;
        Customers.CheckoutSpeedBonus = Research.Has("fast_checkouts") ? 1.15 : 1.0;
        Customers.ScanAsYouShopShare = Research.Has("scan_as_you_shop") ? 0.25 : 0.0;
        Marketing.LoyaltyBonus = Research.Has("loyalty_analytics") ? 0.25 : 0.0;
        Customers.CardShare = Marketing.CardShare;
        bool technician = false;
        foreach (Employee e in Staff.Employees)
            if (e.Role == StaffRole.Maintenance) technician = true;
        Maintenance.BreakdownFactor = (Research.Has("preventive_maintenance") ? 0.5 : 1.0) * (technician ? 0.6 : 1.0);
        Market.RefreshDemand();
    }

    /// <summary>
    /// Continues another simulation on a replacement building (a larger plot). The clock, money and stock
    /// carry over; the old simulation must not be used again.
    /// </summary>
    private Simulation(Simulation previous, BuildingModel building)
    {
        previous.Clock.DayStarted -= previous.OnDayStarted;
        Settings = previous.Settings with { PlotWidthTiles = building.WidthTiles, PlotDepthTiles = building.DepthTiles };
        Registry = previous.Registry;
        Building = building;
        Clock = previous.Clock;
        Finance = previous.Finance;
        Construction = new ConstructionSystem(building, Finance) { FreeConstruction = previous.Construction.FreeConstruction };
        Stock = new StoreStock(building, Registry.Products, Clock, Finance);
        previous.Customers.ClearCustomers(returnBaskets: true);
        previous.Staff.ClearFloor();
        Stock.AdoptState(previous.Stock);
        Nav = new NavGrid(building);
        Customers = new CustomerSystem(building, Nav, Stock, Finance, Clock, Settings.Seed + Clock.Day + 1)
        {
            Reputation = previous.Customers.Reputation,
            ServedAllTime = previous.Customers.ServedAllTime,
            OpensAt = previous.Customers.OpensAt,
            ClosesAt = previous.Customers.ClosesAt,
            SundayOpensAt = previous.Customers.SundayOpensAt,
            SundayClosesAt = previous.Customers.SundayClosesAt,
            Cleanliness = previous.Customers.Cleanliness,
        };
        Staff = new StaffSystem(building, Nav, Stock, Finance, Clock, Customers, Settings.Seed + Clock.Day + 1);
        Staff.AdoptTeam(previous.Staff);
        Market = new MarketSystem(Registry.Products, Stock, Finance, Clock, Customers, Settings.Seed + Clock.Day + 1);
        Market.Adopt(previous.Market);
        Staff.Market = Market;
        Marketing = new MarketingSystem(Finance, Clock, Customers);
        var running = new List<(string, int)>();
        foreach (ActiveCampaign c in previous.Marketing.Campaigns) running.Add((c.Def.Id, c.EndDay));
        Marketing.Restore(previous.Marketing.LoyaltyScheme, previous.Marketing.Members, running);
        Research = previous.Research;
        Maintenance = new MaintenanceSystem(building, Stock, Finance, Clock, Customers, Settings.Seed + Clock.Day + 1) { Disabled = previous.Maintenance.Disabled };
        var broken = new List<(int, double, double, bool)>();
        foreach (Breakdown b in previous.Maintenance.Broken.Values) broken.Add((b.ObjectId, b.Since, b.EngineerDueAt, b.Spoiled));
        Maintenance.Restore(broken);
        Customers.SundayTradingRules = previous.Customers.SundayTradingRules;
        Shoplifting = previous.Shoplifting;
        _autoOrderDay = previous._autoOrderDay;
        HomeDelivery = new HomeDeliverySystem(Stock, Finance, Clock, Customers, Settings.Seed + Clock.Day + 1)
        {
            Enabled = previous.HomeDelivery.Enabled, DeliveredEver = previous.HomeDelivery.DeliveredEver,
        };
        Wire();
    }

    public GameSettings Settings { get; }
    public GameClock Clock { get; }
    public Finance Finance { get; }
    public StoreStock Stock { get; }
    public NavGrid Nav { get; }
    public CustomerSystem Customers { get; }
    public StaffSystem Staff { get; }
    public MarketSystem Market { get; }
    public MarketingSystem Marketing { get; }
    public ResearchSystem Research { get; }
    public MaintenanceSystem Maintenance { get; }
    public HomeDeliverySystem HomeDelivery { get; }
    private int _autoOrderDay = -1;

    /// <summary>The bills for one day at the store as it stands.</summary>
    public DailyOverheads Overheads => DailyOverheads.For(Building, Research.Has("efficient_cooling") ? 0.7 : 1.0);

    /// <summary>What the automatic reordering bought this morning, for the news line: cases and cost.</summary>
    public event Action<int, long>? AutoOrdered;

    /// <summary>Everything that wants the player's attention now, most urgent first.</summary>
    public List<string> Alerts()
    {
        var alerts = new List<string>();
        if (Finance.Balance < -Finance.OverdraftLimitPence)
            alerts.Add($"Beyond the overdraft limit: {Finance.DaysToBankruptcy - Finance.DaysOverLimit} midnights until the bank calls in the debt");
        else if (Finance.Balance < 0) alerts.Add("The bank account is overdrawn");
        foreach (Breakdown b in Maintenance.Broken.Values)
        {
            if (!Building.Objects.TryGetValue(b.ObjectId, out PlacedObject? o)) continue;
            string name = Building.DefOf(o).DisplayName;
            alerts.Add(b.EngineerDueAt >= 0 ? $"{name} has broken down: an engineer is on the way"
                : b.TechnicianId != 0 ? $"{name} has broken down: your technician is mending it"
                : $"{name} has broken down" + (Building.DefOf(o).Temperature != TemperatureClass.Ambient && !b.Spoiled ? " and its stock will spoil" : ""));
        }

        if (Customers.Status == TradingStatus.NoCheckout) alerts.Add(Customers.Lanes.Count == 0 ? "There is no checkout" : "No checkout is open: staffed tills need a cashier");
        if (Customers.Status == TradingStatus.NoWayIn) alerts.Add("Customers cannot get in from the edge of the plot");
        if (Customers.ClosedByLawToday) alerts.Add($"Closed by law today ({Time.Calendar.For(Clock.Date).Name}): large stores may not open");
        if (Customers.UnstaffedCounters.Count > 0 && Customers.IsOpenNow) alerts.Add($"{Customers.UnstaffedCounters.Count} serve-over {(Customers.UnstaffedCounters.Count == 1 ? "counter has" : "counters have")} nobody serving");
        int empty = 0, ranged = 0;
        for (int i = 0; i < Registry.Products.Count; i++)
        {
            if (!Stock.IsRanged(i)) continue;
            ranged++;
            if (Stock.ShelfUnits(i) == 0) empty++;
        }

        if (ranged > 0 && empty * 5 >= ranged) alerts.Add($"{empty} of {ranged} products have sold out on the shelves");
        if (Stock.TotalGoodsInUnits > 0 && !Market.LorryPresent) alerts.Add($"{Stock.TotalGoodsInUnits} units are waiting at the delivery point");
        if (HomeDelivery.Enabled && HomeDelivery.WaitingCount > 0)
        {
            bool driver = false;
            foreach (Employee e in Staff.Employees)
                if (e.Role == StaffRole.Driver) driver = true;
            if (!driver) alerts.Add($"{HomeDelivery.WaitingCount} online orders are waiting and there is no delivery driver");
            else if (HomeDelivery.WaitingCount >= 6) alerts.Add($"{HomeDelivery.WaitingCount} online orders are waiting: one driver cannot keep up");
        }

        if (Customers.Cleanliness < 50)
        {
            bool cleaner = false;
            foreach (Employee e in Staff.Employees)
                if (e.Role == StaffRole.Cleaner) cleaner = true;
            alerts.Add(cleaner ? "The store is dirty: your cleaners cannot keep up, so take on another" : "The store is dirty: hire a cleaner");
        }

        if (Customers.Today.StolenUnits >= 20 && !Customers.GuardOnDuty) alerts.Add($"{Customers.Today.StolenUnits} units have been stolen today and there is no security guard");
        foreach (Employee e in Staff.Employees)
            if (e.Morale < 25) alerts.Add($"{e.Name} is very unhappy and may resign");
        return alerts;
    }


    /// <summary>
    /// Advances the whole simulation by a slice of real time, scaled by the game speed. Called once per
    /// frame by the game; tests call it directly.
    /// </summary>
    public void Tick(double realSeconds)
    {
        if (Clock.Speed == 0 || realSeconds <= 0) return;
        AdvanceMinutes(realSeconds * Clock.Speed);
    }

    /// <summary>Advances the simulation by a number of game minutes, whatever the speed setting.</summary>
    public void AdvanceMinutes(double minutes)
    {
        // Long jumps are cut into steps so that nothing is skipped over.
        const double step = 0.1;
        while (minutes > 0)
        {
            double slice = Math.Min(step, minutes);
            minutes -= slice;
            Clock.AdvanceMinutes(slice);
            Market.Update(slice);
            Maintenance.Update(slice);
            HomeDelivery.Update(slice);
            if (_autoOrderDay != Clock.Day && Clock.Hour >= 5 && Research.Has("auto_order"))
            {
                _autoOrderDay = Clock.Day;
                (int cases, long cost, _) = Stock.OrderToFill();
                if (cases > 0) AutoOrdered?.Invoke(cases, cost);
            }

            Staff.Update(slice);
            Customers.Update(slice);
        }
    }

    private void OnDayStarted(int day)
    {
        // The day that has just ended pays its bills before the books are closed.
        DailyOverheads bills = Overheads;
        Finance.Spend(LedgerCategory.Rent, bills.RentPence);
        Finance.Spend(LedgerCategory.BusinessRates, bills.RatesPence);
        Finance.Spend(LedgerCategory.Utilities, bills.UtilitiesPence);
        Finance.Spend(LedgerCategory.Insurance, bills.InsurancePence);
        Marketing.EndDay(Customers.Today, day);
        Research.EndDay();
        Finance.EndDay();
        Finance.StartDay(day);
        Stock.StartSalesDay(day);
        Market.StartDay(day);
        Maintenance.StartDay();
        HomeDelivery.StartDay();
        Customers.ApplySundayLaw();
        Customers.StartDay();
        Staff.StartDay();
        Stock.RemoveExpired(day);
    }

    /// <summary>Largest plot side, in metres, that expansion will allow.</summary>
    public const int MaxPlotSide = 200;

    /// <summary>
    /// A new simulation with the same store on a plot enlarged by the given number of metres on each
    /// side. The construction history does not carry over.
    /// </summary>
    public Simulation WithExpandedPlot(int addLowX, int addHighX, int addLowZ, int addHighZ) =>
        new(this, Building.Expanded(addLowX, addHighX, addLowZ, addHighZ));

    /// <summary>What the extra land would cost. Nothing when construction is free.</summary>
    public long ExpansionCost(int addLowX, int addHighX, int addLowZ, int addHighZ)
    {
        if (Construction.FreeConstruction) return 0;
        int width = Building.WidthTiles + addLowX + addHighX, depth = Building.DepthTiles + addLowZ + addHighZ;
        return BuildingValue.LandCost(width * depth - Building.WidthTiles * Building.DepthTiles);
    }

    public DefinitionRegistry Registry { get; }
    public BuildingModel Building { get; }
    public ConstructionSystem Construction { get; }
}
