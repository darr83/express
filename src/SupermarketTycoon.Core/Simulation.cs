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
    public long StartingMoneyPence { get; init; } = 75_000_00;

    /// <summary>Sandbox option: build and buy without limit.</summary>
    public bool UnlimitedMoney { get; init; }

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
        Construction = new ConstructionSystem(building);
        Clock = new GameClock();
        Finance = new Finance(Settings.StartingMoneyPence, Settings.UnlimitedMoney);
        Stock = new StoreStock(building, registry.Products, Clock, Finance);
        Nav = new NavGrid(building);
        Customers = new CustomerSystem(building, Nav, Stock, Finance, Clock, Settings.Seed);
        Staff = new StaffSystem(building, Nav, Stock, Finance, Clock, Customers, Settings.Seed);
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
        Construction = new ConstructionSystem(building);
        Clock = previous.Clock;
        Finance = previous.Finance;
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
        Clock.DayStarted += OnDayStarted;
    }

    public GameSettings Settings { get; }
    public GameClock Clock { get; }
    public Finance Finance { get; }
    public StoreStock Stock { get; }
    public NavGrid Nav { get; }
    public CustomerSystem Customers { get; }
    public StaffSystem Staff { get; }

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
            Staff.Update(slice);
            Customers.Update(slice);
        }
    }

    private void OnDayStarted(int day)
    {
        Finance.StartDay(day);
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

    public DefinitionRegistry Registry { get; }
    public BuildingModel Building { get; }
    public ConstructionSystem Construction { get; }
}
