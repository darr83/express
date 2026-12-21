using System;
using System.Linq;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Customers;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Navigation;
using SupermarketTycoon.Core.Persistence;
using SupermarketTycoon.Core.Time;
using Xunit;

namespace SupermarketTycoon.Core.Tests;

public class CustomerTests
{
    /// <summary>
    /// A 20 x 14 m shop in the middle of a 30 x 24 m plot, with one door in the front wall, one stocked
    /// gondola and chiller, back-stock storage and a checkout.
    /// </summary>
    internal static (Simulation Sim, int Gondola, int Chiller, int Till) Shop(int till = TestWorld.Till, bool door = true, bool stock = true, bool organic = false)
    {
        Simulation sim = TestWorld.Sim(30, 24);
        ConstructionSystem c = sim.Construction;
        Assert.True(c.Execute(new PaintFloorCommand(new TileRect(5, 5, 20, 14), 0)).Ok);
        Assert.True(c.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAroundRect(5, 5, 25, 19), 0)).Ok);
        if (door) Assert.True(c.Execute(new PlaceOpeningCommand(TestWorld.Door, new EdgePos(15, 19, EdgeAxis.X), false)).Ok);
        var gondola = new PlaceObjectCommand(TestWorld.Gondola, new CellPos(40, 40), Rotation.R0);
        var chiller = new PlaceObjectCommand(TestWorld.Chiller, new CellPos(60, 24), Rotation.R0);
        var checkout = new PlaceObjectCommand(till, new CellPos(72, 56), Rotation.R0);
        Assert.True(c.Execute(gondola).Ok);
        Assert.True(c.Execute(chiller).Ok);
        Assert.True(c.Execute(checkout).Ok);
        Assert.True(c.Execute(new PlaceObjectCommand(TestWorld.Racking, new CellPos(24, 24), Rotation.R0)).Ok);
        Assert.True(c.Execute(new PlaceObjectCommand(TestWorld.ColdStore, new CellPos(84, 24), Rotation.R0)).Ok);
        if (stock)
        {
            var cat = sim.Registry.Products;
            Assert.True(sim.Stock.Allocate(gondola.ObjectId, 1, cat.IndexOf("beans"), 6).Ok);
            Assert.True(sim.Stock.Allocate(gondola.ObjectId, 4, cat.IndexOf("cola_can"), 6).Ok);
            Assert.True(sim.Stock.Allocate(chiller.ObjectId, 1, cat.IndexOf("milk"), 6).Ok);
            for (int i = 0; i < 6; i++)
            {
                sim.Stock.OrderToFill();
                sim.Stock.RestockAll();
            }

            Assert.True(sim.Stock.ShelfUnits(cat.IndexOf("beans")) > 0 && sim.Stock.ShelfUnits(cat.IndexOf("milk")) > 0);
        }

        if (!organic)
        {
            sim.Customers.ClosesAt = sim.Customers.OpensAt;
            sim.Customers.SundayClosesAt = sim.Customers.SundayOpensAt;
        }
   // only the customers the test brings in
        return (sim, gondola.ObjectId, chiller.ObjectId, checkout.ObjectId);
    }

    internal static int UnitsInStore(Simulation sim)
    {
        int n = 0;
        for (int i = 0; i < sim.Registry.Products.Count; i++) n += sim.Stock.ShelfUnits(i) + sim.Stock.WarehouseUnits(i);
        return n;
    }

    [Fact]
    public void WallsBlockAndDoorsLetPeopleThrough()
    {
        (Simulation sim, _, _, _) = Shop();
        NavGrid nav = sim.Nav;
        var outside = new NavCell(2, 2);
        var inside = new NavCell(24, 30);     // (12 m, 15 m)
        Assert.True(nav.IsWalkable(outside) && nav.IsWalkable(inside));
        FlowField field = nav.FieldTo(inside)!;
        Assert.True(field.Reaches(outside));
        // The only way in is the door in the front wall at x = 15..16 m, z = 19 m, so the walk is far longer than the straight line.
        Assert.True(field.Metres(outside) > 25f, $"route was {field.Metres(outside)} m");
        Assert.False(nav.CanStep(new NavCell(20, 37), new NavCell(20, 38)));    // through the front wall
        Assert.True(nav.CanStep(new NavCell(30, 37), new NavCell(30, 38)));     // through the doorway

        // Equipment blocks the squares it stands on.
        Assert.False(nav.IsWalkable(new NavCell(21, 21)));   // gondola at cells 40..44 = squares 20..21

        // Take the door away and the inside is cut off.
        PlacedOpening doorway = sim.Building.Openings.Values.Single();
        Assert.True(sim.Construction.Execute(new RemoveOpeningCommand(doorway.Id)).Ok);
        Assert.False(sim.Nav.FieldTo(inside)!.Reaches(outside));
    }

    [Fact]
    public void ACustomerShopsPaysAndLeaves()
    {
        (Simulation sim, _, _, int till) = Shop();
        int before = UnitsInStore(sim);
        long balance = sim.Finance.Balance;
        Customer? c = sim.Customers.Enter(CustomerProfile.All.First(p => p.Type == CustomerType.WeeklyShopper));
        Assert.NotNull(c);
        Assert.True(c!.ListLength > 0);
        sim.AdvanceMinutes(240);
        Assert.True(sim.Customers.Customers.Count == 0, $"still here: {c.State} at ({c.X:0.00},{c.Z:0.00}) basket {c.BasketUnits} thought '{c.Thought}' queue {c.QueueWait:0.0}");
        Assert.Equal(1, sim.Customers.Today.Entered);
        Assert.Equal(1, sim.Customers.Today.Served);
        Assert.Equal(1, sim.Finance.Today.Transactions);
        long takings = sim.Finance.Today.Income[(int)LedgerCategory.Sales];
        Assert.True(takings > 0);
        Assert.Equal(balance + takings, sim.Finance.Balance);
        Assert.Equal(before - sim.Finance.Today.UnitsSold, UnitsInStore(sim));
        Assert.Equal(1, sim.Customers.Lanes[till].ServedToday);
        Assert.True(takings <= c.BudgetPence);
        Assert.Equal(takings, c.PaidPence);
        Assert.Equal(0, c.BasketUnits);
    }

    [Fact]
    public void EmptyShelvesLoseSalesAndReputation()
    {
        (Simulation sim, int gondola, int chiller, _) = Shop();
        // Sell out of everything by taking it off the shelves ourselves.
        foreach (int fixture in new[] { gondola, chiller })
            for (int shelf = 0; shelf < 6; shelf++)
                foreach (int product in sim.Stock.ProductsOn(fixture).ToArray())
                    sim.Stock.TakeFromShelf(fixture, shelf, product, 10_000);
        double reputation = sim.Customers.Reputation;
        for (int i = 0; i < 5; i++) sim.Customers.Enter();
        sim.AdvanceMinutes(120);
        Assert.Empty(sim.Customers.Customers);
        Assert.Equal(5, sim.Customers.Today.LeftEmptyHanded);
        Assert.True(sim.Customers.Today.LostSales[(int)LostSaleReason.OutOfStock] > 0);
        Assert.Equal(0, sim.Finance.Today.Transactions);
        Assert.True(sim.Customers.Reputation < reputation);
        Assert.NotEmpty(sim.Customers.Thoughts);
    }

    [Fact]
    public void OverpricedProductsAreLeftOnTheShelf()
    {
        (Simulation sim, _, _, _) = Shop();
        var cat = sim.Registry.Products;
        for (int i = 0; i < cat.Count; i++) sim.Stock.SetRetailPrice(i, cat[i].RrpPence * 3);
        for (int i = 0; i < 6; i++) sim.Customers.Enter();
        sim.AdvanceMinutes(120);
        Assert.True(sim.Customers.Today.LostSales[(int)LostSaleReason.TooExpensive] > 0);
        Assert.Equal(0, sim.Finance.Today.Transactions);
    }

    [Fact]
    public void NobodyComesWithoutADoorOrACheckout()
    {
        (Simulation closedIn, _, _, _) = Shop(door: false, organic: true);
        closedIn.AdvanceMinutes(GameClock.MinutesPerDay);
        Assert.Equal(0, closedIn.Finance.History[0].Customers);
        Assert.Null(closedIn.Customers.Enter());

        (Simulation sim, _, _, int till) = Shop(organic: true);
        Assert.True(sim.Construction.Execute(new RemoveObjectCommand(till)).Ok);
        sim.AdvanceMinutes(6 * 60);   // to midday
        Assert.Equal(TradingStatus.NoCheckout, sim.Customers.Status);
        Assert.Equal(0, sim.Customers.Today.Entered);
    }

    [Fact]
    public void ADayOfTradingAddsUp()
    {
        (Simulation sim, _, _, _) = Shop(organic: true);
        var cat = sim.Registry.Products;
        int before = UnitsInStore(sim);
        long balance = sim.Finance.Balance;
        sim.AdvanceMinutes(30);
        Assert.Equal(TradingStatus.Closed, sim.Customers.Status);         // 06:30, before opening
        sim.AdvanceMinutes(GameClock.MinutesPerDay - 6 * 60 - 31);        // to 23:59
        DayLedger day = sim.Finance.Today;
        Assert.True(day.Customers > 10, $"only {day.Customers} customers came");
        Assert.True(day.Transactions > 0);
        Assert.Empty(sim.Customers.Customers);                              // everyone has gone home by midnight
        Assert.Equal(balance + day.Income[(int)LedgerCategory.Sales], sim.Finance.Balance);
        // Every unit is accounted for: still in the store, sold, or written off after being abandoned.
        Assert.Equal(before, UnitsInStore(sim) + day.UnitsSold + (int)sim.Stock.WastedUnits);
        Assert.Equal(day.Customers, sim.Customers.Today.Departed);
    }

    [Fact]
    public void ASlowTillMakesPeopleWalkOut()
    {
        (Simulation sim, _, _, _) = Shop(TestWorld.SlowTill);
        int before = UnitsInStore(sim);
        for (int i = 0; i < 8; i++) sim.Customers.Enter(CustomerProfile.All.First(p => p.Type == CustomerType.Convenience));
        sim.AdvanceMinutes(60);
        Assert.True(sim.Customers.Today.WalkedOutOfQueue > 0);
        // Their shopping went back into stock or, for chilled food, was written off.
        int inBaskets = sim.Customers.Customers.Sum(c => c.BasketUnits);
        Assert.Equal(before, UnitsInStore(sim) + inBaskets + sim.Finance.Today.UnitsSold + (int)sim.Stock.WastedUnits);
    }

    [Fact]
    public void SavingPutsBasketsBackAndKeepsReputation()
    {
        (Simulation sim, _, _, _) = Shop();
        for (int i = 0; i < 6; i++) sim.Customers.Enter(CustomerProfile.All.First(p => p.Type == CustomerType.WeeklyShopper));
        sim.AdvanceMinutes(25);
        Assert.Contains(sim.Customers.Customers, c => c.BasketUnits > 0);
        int inBaskets = sim.Customers.Customers.Sum(c => c.BasketUnits);
        int inStore = UnitsInStore(sim);
        sim.Customers.Reputation = 63.5;

        byte[] bytes = SaveSystem.Save(sim, "Test", new DateTime(2027, 1, 4, 12, 0, 0, DateTimeKind.Utc));
        Assert.Equal(inStore, UnitsInStore(sim));                           // saving does not disturb the running game
        Simulation loaded = SaveSystem.Load(bytes, TestWorld.Registry()).Simulation;
        Assert.Empty(loaded.Customers.Customers);
        Assert.Equal(inStore + inBaskets, UnitsInStore(loaded));
        Assert.Equal(63.5, loaded.Customers.Reputation, 3);
    }
}
