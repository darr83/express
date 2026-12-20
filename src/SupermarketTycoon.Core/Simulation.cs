using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Construction;
using System;
using SupermarketTycoon.Core.Customers;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Core.Navigation;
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
    public const string GameVersion = "0.1.0";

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
        Clock.DayStarted += OnDayStarted;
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
        Clock.DayStarted += OnDayStarted;
    }

    public GameSettings Settings { get; }
    public GameClock Clock { get; }
    public Finance Finance { get; }
    public StoreStock Stock { get; }
    public NavGrid Nav { get; }
    public CustomerSystem Customers { get; }
    public StaffSystem Staff { get; }
    public MarketSystem Market { get; }

    /// <summary>The bills for one day at the store as it stands.</summary>
    public DailyOverheads Overheads => DailyOverheads.For(Building);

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
        Finance.EndDay();
        Finance.StartDay(day);
        Market.StartDay(day);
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
