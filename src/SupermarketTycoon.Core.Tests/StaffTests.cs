using System;
using System.Linq;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Customers;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Persistence;
using SupermarketTycoon.Core.Staff;
using SupermarketTycoon.Core.Time;
using Xunit;

namespace SupermarketTycoon.Core.Tests;

public class StaffTests
{
    private static Employee Hire(Simulation sim, StaffRole role, string? shift = null)
    {
        Applicant a = sim.Staff.Applicants.First(x => x.Role == role);
        Employee? e = sim.Staff.Hire(a.Id, shift);
        Assert.NotNull(e);
        Assert.Equal(a.AskingWagePence, e!.WagePence);
        return e;
    }

    [Fact]
    public void ApplicantsAreOnlyForJobsThatExist()
    {
        Simulation sim = TestWorld.Sim();
        Assert.NotEmpty(sim.Staff.Applicants);
        Assert.All(sim.Staff.Applicants, a => Assert.True(RoleInfo.Of(a.Role).Hireable));
        Assert.Equal(StaffSystem.ApplicantsPerRole, sim.Staff.Applicants.Count(a => a.Role == StaffRole.Cashier));
        int first = sim.Staff.Applicants[0].Id;
        sim.AdvanceMinutes(GameClock.MinutesPerDay);
        Assert.DoesNotContain(sim.Staff.Applicants, a => a.Id == first);   // a new set each day
    }

    [Fact]
    public void AStaffedTillIsShutWithoutACashier()
    {
        (Simulation sim, _, _, int till) = CustomerTests.Shop(TestWorld.StaffedTill);
        sim.AdvanceMinutes(1);
        Assert.False(sim.Customers.Lanes[till].IsOpen);
        Customer shopper = sim.Customers.Enter(CustomerProfile.All.First(p => p.Type == CustomerType.Convenience))!;
        sim.AdvanceMinutes(90);
        Assert.Equal(0, sim.Finance.Today.Transactions);
        Assert.Equal(0, shopper.PaidPence);

        Employee cashier = Hire(sim, StaffRole.Cashier, "open");
        sim.AdvanceMinutes(40);
        Assert.True(cashier.AtPost, $"cashier is {cashier.State}: {cashier.Activity}");
        Assert.True(sim.Customers.Lanes[till].IsOpen);
        Assert.Equal(cashier.Id, sim.Customers.Lanes[till].Cashier);

        sim.Customers.Enter(CustomerProfile.All.First(p => p.Type == CustomerType.Convenience));
        sim.AdvanceMinutes(90);
        Assert.Equal(1, sim.Finance.Today.Transactions);

        // Dismissing the cashier shuts the till again.
        Assert.True(sim.Staff.Dismiss(cashier.Id));
        sim.AdvanceMinutes(1);
        Assert.False(sim.Customers.Lanes[till].IsOpen);
    }

    [Fact]
    public void StackersCarryStockFromTheWarehouseToTheShelves()
    {
        (Simulation sim, int gondola, _, _) = CustomerTests.Shop(stock: false);
        var cat = sim.Registry.Products;
        int beans = cat.IndexOf("beans"), cola = cat.IndexOf("cola_can");
        Assert.True(sim.Stock.Allocate(gondola, 1, beans, 6).Ok);
        Assert.True(sim.Stock.Allocate(gondola, 4, cola, 6).Ok);   // the back of the unit
        sim.Stock.OrderToFill();
        int total = CustomerTests.UnitsInStore(sim);
        Assert.Equal(0, sim.Stock.ShelfUnits(beans));

        Employee stacker = Hire(sim, StaffRole.ShelfStacker, "open");
        bool carried = false;
        for (int i = 0; i < 240 && (sim.Stock.ShelfUnits(beans) < sim.Stock.ShelfCapacity(beans) || sim.Stock.ShelfUnits(cola) < sim.Stock.ShelfCapacity(cola)); i++)
        {
            sim.AdvanceMinutes(1);
            carried |= stacker.CarriedUnits > 0;
            // Nothing is created or lost on the way.
            Assert.Equal(total, CustomerTests.UnitsInStore(sim) + sim.Staff.CarriedUnits);
        }

        Assert.True(carried);
        Assert.Equal(sim.Stock.ShelfCapacity(beans), sim.Stock.ShelfUnits(beans));
        Assert.Equal(sim.Stock.ShelfCapacity(cola), sim.Stock.ShelfUnits(cola));
        Assert.Equal(0, sim.Staff.CarriedUnits);
    }

    [Fact]
    public void WagesArePaidForTheHoursWorked()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop();
        Employee cleaner = Hire(sim, StaffRole.Cleaner, "early");   // 06:00 to 14:00, and it is 06:00 now
        long before = sim.Finance.Balance;
        sim.AdvanceMinutes(17 * 60);   // 23:00
        Assert.Equal(StaffState.OffDuty, cleaner.State);
        long wages = sim.Finance.Today.Expense[(int)LedgerCategory.Wages];
        // Eight hours less a half-hour unpaid break.
        double expected = cleaner.WagePence * 7.5;
        Assert.InRange(wages, expected * 0.97, expected * 1.03);
        Assert.Equal(before - wages, sim.Finance.Balance);
        Assert.InRange(cleaner.HoursWorked, 7.3, 7.7);
    }

    [Fact]
    public void NobodyWorksOnTheirDayOffOrOnACourse()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop();
        Employee manager = Hire(sim, StaffRole.Manager, "open");
        sim.Staff.SetDaysOff(manager.Id, sim.Clock.DayOfWeek, DayOfWeek.Sunday);
        sim.AdvanceMinutes(8 * 60);
        Assert.Equal(StaffState.OffDuty, manager.State);
        Assert.Equal(0, manager.HoursWorked);

        Employee stacker = Hire(sim, StaffRole.ShelfStacker, "open");
        double skill = stacker.Skill;
        long balance = sim.Finance.Balance;
        Assert.True(sim.Staff.Train(stacker.Id));
        Assert.Equal(balance - StaffSystem.TrainingCostPence, sim.Finance.Balance);
        Assert.Equal(StaffState.Training, stacker.State);
        sim.AdvanceMinutes(GameClock.MinutesPerDay);        // tomorrow: still away
        Assert.Equal(StaffState.Training, stacker.State);
        sim.AdvanceMinutes(GameClock.MinutesPerDay);        // the day after: back, and better
        Assert.NotEqual(StaffState.Training, stacker.State);
        Assert.True(stacker.Skill > skill);
    }

    [Fact]
    public void ACleanerKeepsTheStoreClean()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop();
        sim.Customers.Cleanliness = 40;
        sim.AdvanceMinutes(60);
        Assert.InRange(sim.Customers.Cleanliness, 39.9, 40.1);   // nobody about: it neither improves nor worsens
        Hire(sim, StaffRole.Cleaner, "open");
        sim.AdvanceMinutes(120);
        Assert.True(sim.Customers.Cleanliness > 70, $"cleanliness {sim.Customers.Cleanliness}");
    }

    [Fact]
    public void PayAndConditionsMoveMorale()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop();
        Employee a = Hire(sim, StaffRole.Cashier);
        Employee b = Hire(sim, StaffRole.Cashier);
        int wage = a.WagePence;
        sim.Staff.GiveRaise(a.Id, 20);
        Assert.Equal((int)Math.Round(wage * 1.2), a.WagePence);
        for (int day = 0; day < 6; day++) sim.AdvanceMinutes(GameClock.MinutesPerDay);
        Assert.True(a.Morale > b.Morale + 5, $"{a.Morale} against {b.Morale}");
    }

    [Fact]
    public void TheTeamSurvivesSavingAndABiggerPlot()
    {
        (Simulation sim, int gondola, _, _) = CustomerTests.Shop(stock: false);
        var cat = sim.Registry.Products;
        sim.Stock.Allocate(gondola, 1, cat.IndexOf("beans"), 6);
        sim.Stock.OrderToFill();
        Employee stacker = Hire(sim, StaffRole.ShelfStacker, "open");
        Employee cashier = Hire(sim, StaffRole.Cashier, "late");
        sim.Staff.GiveRaise(cashier.Id, 10);
        int total = CustomerTests.UnitsInStore(sim);
        for (int i = 0; i < 60 && stacker.CarriedUnits == 0; i++) sim.AdvanceMinutes(1);
        Assert.True(stacker.CarriedUnits > 0);

        Simulation loaded = SaveSystem.Load(SaveSystem.Save(sim, "Test", DateTime.UtcNow), TestWorld.Registry()).Simulation;
        Assert.Equal(2, loaded.Staff.Employees.Count);
        Employee again = loaded.Staff.Find(cashier.Id)!;
        Assert.Equal(cashier.Name, again.Name);
        Assert.Equal(cashier.WagePence, again.WagePence);
        Assert.Equal("late", again.Shift.Id);
        Assert.Equal(total, CustomerTests.UnitsInStore(loaded));        // what was being carried is back in the warehouse

        Simulation bigger = sim.WithExpandedPlot(0, 8, 0, 0);
        Assert.Equal(2, bigger.Staff.Employees.Count);
        Assert.Equal(total, CustomerTests.UnitsInStore(bigger));
        bigger.AdvanceMinutes(180);
        Assert.Equal(bigger.Stock.ShelfCapacity(cat.IndexOf("beans")), bigger.Stock.ShelfUnits(cat.IndexOf("beans")));
    }
}
