using System;
using System.Linq;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Customers;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Operations;
using SupermarketTycoon.Core.Persistence;
using SupermarketTycoon.Core.Staff;
using SupermarketTycoon.Core.Time;
using Xunit;

namespace SupermarketTycoon.Core.Tests;

public class PolishTests
{
    private static Employee Hire(Simulation sim, StaffRole role)
    {
        Employee e = sim.Staff.Hire(sim.Staff.Applicants.First(a => a.Role == role).Id, "open")!;
        sim.Staff.SetDaysOff(e.Id, DayOfWeek.Saturday, DayOfWeek.Sunday);
        return e;
    }

    [Fact]
    public void ADriverPicksAnOnlineOrderAndTheMoneyComesInWhenItIsDelivered()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop();
        HomeDeliverySystem home = sim.HomeDelivery;
        Assert.False(home.Enabled);
        Employee driver = Hire(sim, StaffRole.Driver);
        sim.AdvanceMinutes(60);
        Assert.Contains("switched off", driver.Activity);

        home.Enabled = true;
        int units = CustomerTests.UnitsInStore(sim);
        long balance = sim.Finance.Balance;
        OnlineOrder order = home.PlaceOrder()!;
        Assert.Equal(OnlineOrderStatus.Waiting, order.Status);
        Assert.InRange(order.Lines.Count, 1, 6);

        for (int i = 0; i < 90 && order.Status is OnlineOrderStatus.Waiting or OnlineOrderStatus.Picking; i++) sim.AdvanceMinutes(1);
        Assert.Equal(OnlineOrderStatus.OutForDelivery, order.Status);
        Assert.True(driver.Away);
        Assert.Equal(order.UnitsWanted, order.UnitsPicked);
        Assert.Equal(units - order.UnitsPicked, CustomerTests.UnitsInStore(sim));

        long before = sim.Finance.Today.Income[(int)LedgerCategory.Sales];
        sim.AdvanceMinutes(HomeDeliverySystem.RoundMinutes + 1);
        Assert.Equal(OnlineOrderStatus.Delivered, order.Status);
        Assert.False(driver.Away);
        Assert.Equal(1, home.DeliveredToday);
        Assert.Equal(before + order.ValuePence, sim.Finance.Today.Income[(int)LedgerCategory.Sales]);
        Assert.Equal(HomeDeliverySystem.DeliveryFeePence, sim.Finance.Today.Income[(int)LedgerCategory.Other]);
        Assert.Equal(order.UnitsPicked, sim.Finance.Today.UnitsSold);
    }


    [Fact]
    public void OrdersNobodyDeliversAreMissedAtMidnight()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop();
        sim.HomeDelivery.Enabled = true;
        OnlineOrder order = sim.HomeDelivery.PlaceOrder()!;
        Assert.Contains(sim.Alerts(), a => a.Contains("no delivery driver"));
        double reputation = sim.Customers.Reputation;
        sim.AdvanceMinutes(GameClock.MinutesPerDay);
        Assert.Equal(OnlineOrderStatus.Missed, order.Status);
        Assert.True(sim.Customers.Reputation < reputation);

        Simulation loaded = SaveSystem.Load(SaveSystem.Save(sim, "Test", DateTime.UtcNow), TestWorld.Registry()).Simulation;
        Assert.True(loaded.HomeDelivery.Enabled);
    }

    [Fact]
    public void CustomersDoNotShopInStaffAreas()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop();
        int before = CustomerTests.UnitsInStore(sim);
        // The whole shop becomes a warehouse zone: nothing in it is for sale.
        Assert.True(sim.Construction.Execute(new PaintZoneCommand(new TileRect(5, 5, 20, 14), ZoneType.Warehouse)).Ok);
        Customer c = sim.Customers.Enter(CustomerProfile.All.First(p => p.Type == CustomerType.WeeklyShopper))!;
        sim.AdvanceMinutes(120);
        Assert.Equal(before, CustomerTests.UnitsInStore(sim));
        Assert.Equal(0, c.PaidPence);

        Assert.True(sim.Construction.Execute(new PaintZoneCommand(new TileRect(5, 5, 20, 14), ZoneType.SalesFloor)).Ok);
        sim.Customers.Enter(CustomerProfile.All.First(p => p.Type == CustomerType.WeeklyShopper));
        sim.AdvanceMinutes(180);
        Assert.True(CustomerTests.UnitsInStore(sim) < before);
    }

    [Fact]
    public void ACrowdSlowsPeopleDownButEverybodyStillGetsServed()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop();
        for (int i = 0; i < 25; i++) sim.Customers.Enter(CustomerProfile.All.First(p => p.Type == CustomerType.WeeklyShopper));
        sim.AdvanceMinutes(8 * 60);
        Assert.Empty(sim.Customers.Customers);
        Assert.Equal(25, sim.Customers.Today.Entered);
        Assert.Contains(sim.Customers.Thoughts, t => t.Contains("crowded"));
    }

    [Fact]
    public void ALargeBusyStoreSimulatesADayQuickly()
    {
        Simulation sim = TestWorld.Sim(80, 60);
        ConstructionSystem c = sim.Construction;
        Assert.True(c.Execute(new PaintFloorCommand(new TileRect(5, 5, 70, 50), 0)).Ok);
        Assert.True(c.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAroundRect(5, 5, 75, 55), 0)).Ok);
        Assert.True(c.Execute(new PlaceOpeningCommand(TestWorld.Door, new EdgePos(40, 55, EdgeAxis.X), false)).Ok);
        var cat = sim.Registry.Products;
        int fixtures = 0;
        for (int row = 0; row < 10; row++)
            for (int i = 0; i < 24; i++)
            {
                var place = new PlaceObjectCommand(TestWorld.Gondola, new CellPos(40 + i * 8, 40 + row * 16), Rotation.R0);
                if (!c.Execute(place).Ok) continue;
                fixtures++;
                sim.Stock.Allocate(place.ObjectId, 1, cat.IndexOf("beans"), 6);
                sim.Stock.Allocate(place.ObjectId, 4, cat.IndexOf("cola_can"), 6);
            }

        Assert.True(fixtures >= 200, $"{fixtures} fixtures");
        for (int i = 0; i < 6; i++) Assert.True(c.Execute(new PlaceObjectCommand(TestWorld.Till, new CellPos(60 + i * 12, 208), Rotation.R0)).Ok);
        Assert.True(c.Execute(new PlaceObjectCommand(TestWorld.Racking, new CellPos(24, 24), Rotation.R0)).Ok);
        sim.Stock.OrderToFill();
        sim.Stock.RestockAll();
        for (int i = 0; i < 300; i++) sim.Customers.Enter(CustomerProfile.All[i % CustomerProfile.All.Count]);
        Assert.True(sim.Customers.Customers.Count >= 250);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        sim.AdvanceMinutes(60);
        watch.Stop();
        // An hour of game time is 60 seconds of play at normal speed and 7.5 seconds at 8×.
        Assert.True(watch.Elapsed.TotalSeconds < 3.0, $"an hour with 300 customers took {watch.Elapsed.TotalSeconds:0.00} s");
    }
}
