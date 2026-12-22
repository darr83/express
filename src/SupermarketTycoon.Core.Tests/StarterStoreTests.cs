using System;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Customers;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace SupermarketTycoon.Core.Tests;

/// <summary>The ready-built store, run on the game's real content.</summary>
public class StarterStoreTests
{
    private readonly ITestOutputHelper _output;

    public StarterStoreTests(ITestOutputHelper output) => _output = output;

    private static Simulation Ready(int width = 48, int depth = 32)
    {
        var sim = new Simulation(GameContent.Registry(), new GameSettings { PlotWidthTiles = width, PlotDepthTiles = depth, StartingMoneyPence = 50_000_00 });
        Assert.Empty(StarterStore.Build(sim));
        return sim;
    }

    [Fact]
    public void Everything_is_placed_stocked_and_staffed_at_no_cost()
    {
        Simulation sim = Ready();
        Assert.Equal(50_000_00, sim.Finance.Balance);
        Assert.Equal(0, sim.Finance.Today.TotalExpense);
        Assert.False(sim.Construction.CanUndo);
        Assert.False(sim.Market.InstantDeliveries);
        Assert.True(sim.Staff.Employees.Count >= 8, $"{sim.Staff.Employees.Count} staff");
        int ranged = 0, empty = 0;
        for (int i = 0; i < sim.Registry.Products.Count; i++)
        {
            if (!sim.Stock.IsRanged(i)) continue;
            ranged++;
            if (sim.Stock.ShelfUnits(i) == 0) empty++;
        }

        Assert.True(ranged > 250, $"{ranged} products");
        Assert.True(empty * 20 < ranged, $"{empty} of {ranged} are empty");
    }

    [Theory]
    [InlineData(48, 32)]
    [InlineData(72, 48)]
    [InlineData(200, 200)]
    public void It_fits_every_plot_it_is_offered_on(int width, int depth) => Ready(width, depth);

    [Fact]
    public void A_plot_that_is_too_small_is_refused()
    {
        var sim = new Simulation(GameContent.Registry(), new GameSettings { PlotWidthTiles = 32, PlotDepthTiles = 24 });
        Assert.NotEmpty(StarterStore.Build(sim));
        Assert.Empty(sim.Building.Objects);
    }

    [Fact]
    public void It_trades_from_the_first_morning_and_can_make_a_living()
    {
        Simulation sim = Ready();
        long start = sim.Finance.Balance;
        sim.AdvanceMinutes(5 * 60);
        Assert.Equal(TradingStatus.Open, sim.Customers.Status);
        Assert.True(sim.Customers.Today.Served > 10, $"{sim.Customers.Today.Served} served by 11:00");
        for (int day = 0; day < 7; day++)
        {
            sim.AdvanceMinutes(12 * 60 + 50);
            CustomerStats t = sim.Customers.Today;
            _output.WriteLine($"  entered {t.Entered} served {t.Served} walked {t.WalkedOutOfQueue} empty {t.LeftEmptyHanded} sat {t.AverageSatisfaction:0} lost {string.Join("/", t.LostSales)} stacked {sim.Staff.StackedUnitsToday} putaway {sim.Staff.PutAwayUnitsToday} clean {sim.Customers.Cleanliness:0} goodsin {sim.Stock.TotalGoodsInUnits}");
            sim.AdvanceMinutes(24 * 60 - 12 * 60 - 50);
            sim.Stock.OrderToFill();
            DayLedger d = sim.Finance.History[^2];
            _output.WriteLine($"day {d.Day}: sales {Finance.Format(d.Income[(int)LedgerCategory.Sales])}, {d.Transactions} transactions, net {Finance.Format(d.NetProfit)}, " +
                              $"wages {Finance.Format(d.Expense[(int)LedgerCategory.Wages])}, reputation {sim.Customers.Reputation:0}, bank {Finance.Format(sim.Finance.Balance)}, stock {Finance.Format(sim.Stock.StockValue())}, alerts {string.Join("; ", sim.Alerts())}");
        }

        Assert.True(sim.Finance.Balance > start * 0.6, $"the bank fell to {Finance.Format(sim.Finance.Balance)}");
        Assert.True(sim.Customers.Reputation > 40, $"reputation {sim.Customers.Reputation:0}");
    }

    [Fact]
    public void It_survives_saving_and_loading()
    {
        Simulation sim = Ready();
        LoadResult loaded = SaveSystem.Load(SaveSystem.Save(sim, "Corner Shop", DateTime.UtcNow), sim.Registry);
        Assert.Empty(loaded.Warnings);
        Assert.Equal(sim.Building.Objects.Count, loaded.Simulation.Building.Objects.Count);
        Assert.Equal(sim.Staff.Employees.Count, loaded.Simulation.Staff.Employees.Count);
        Assert.Equal(ZoneType.CarPark, loaded.Simulation.Building.GetZone(new TilePos(12, 27)));
    }
}
