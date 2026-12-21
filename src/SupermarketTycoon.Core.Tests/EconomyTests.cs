using System;
using System.Linq;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Customers;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Persistence;
using SupermarketTycoon.Core.Staff;
using SupermarketTycoon.Core.Time;
using Xunit;

namespace SupermarketTycoon.Core.Tests;

public class EconomyTests
{
    private static Simulation Paying(long money = 1_000_00) =>
        new(TestWorld.Registry(), new GameSettings { PlotWidthTiles = 20, PlotDepthTiles = 20, StartingMoneyPence = money });

    /// <summary>The usual test shop, but with real deliveries.</summary>
    private static (Simulation Sim, int Gondola) DeliveredShop()
    {
        (Simulation sim, int gondola, _, _) = CustomerTests.Shop(stock: false);
        sim.Market.InstantDeliveries = false;
        Assert.True(sim.Stock.Allocate(gondola, 1, sim.Registry.Products.IndexOf("beans"), 6).Ok);
        return (sim, gondola);
    }

    [Fact]
    public void BuildingIsPaidForAndRefusedWithoutTheMoney()
    {
        Simulation sim = Paying(1_000_00);
        ConstructionSystem c = sim.Construction;
        Assert.True(c.Execute(new PaintFloorCommand(new TileRect(2, 2, 6, 6), 0)).Ok);   // the test floor is free
        var first = new PlaceObjectCommand(TestWorld.Shelf, new CellPos(12, 12), Rotation.R0);
        Assert.True(c.Execute(first).Ok);
        Assert.Equal(700_00, sim.Finance.Balance);
        Assert.Equal(300_00, sim.Finance.Today.Expense[(int)LedgerCategory.Construction]);
        Assert.True(c.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(12, 20), Rotation.R0)).Ok);
        Assert.True(c.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(12, 28), Rotation.R0)).Ok);
        Assert.Equal(100_00, sim.Finance.Balance);

        // A fourth cannot be afforded: nothing is built and nothing is charged.
        int objects = sim.Building.Objects.Count;
        Assert.Equal(PlacementError.NotEnoughMoney, c.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(24, 12), Rotation.R0)).Error);
        Assert.Equal(objects, sim.Building.Objects.Count);
        Assert.Equal(100_00, sim.Finance.Balance);

        // Undo is a full refund; selling something already bought gives half back.
        Assert.True(c.Undo());
        Assert.Equal(400_00, sim.Finance.Balance);
        Assert.True(c.Execute(new RemoveObjectCommand(first.ObjectId)).Ok);
        Assert.Equal(550_00, sim.Finance.Balance);
        Assert.True(c.Undo());                       // changed my mind: buy it back for what I was given
        Assert.Equal(400_00, sim.Finance.Balance);
        Assert.Equal(BuildingValue.Of(sim.Building), 1_000_00 - sim.Finance.Balance);
    }

    [Fact]
    public void WallsCostMoneyByTheMetreAndLandByTheSquareMetre()
    {
        Simulation sim = Paying(10_000_00);
        Assert.True(sim.Construction.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAlongLine(2, 2, 8, 2), 0)).Ok);
        Assert.Equal(6 * 50_00, sim.Construction.LastCostPence);
        Assert.Equal(8 * 20 * BuildingValue.LandPencePerTile, sim.ExpansionCost(0, 8, 0, 0));
    }

    [Fact]
    public void AnOrderComesOnALorryAndIsPutAway()
    {
        (Simulation sim, _) = DeliveredShop();
        int beans = sim.Registry.Products.IndexOf("beans");
        long before = sim.Finance.Balance;
        (int cases, long cost, _) = sim.Stock.OrderToFill();
        Assert.True(cases > 0);
        Assert.Equal(0, sim.Stock.WarehouseUnits(beans));
        Assert.Equal(cases * 12, sim.Stock.OnOrderUnits(beans));
        Delivery delivery = Assert.Single(sim.Market.Deliveries);
        Assert.Equal(DeliveryStatus.Ordered, delivery.Status);
        Assert.Equal(before - cost - delivery.FeePence, sim.Finance.Balance);
        Assert.Equal(delivery.FeePence, sim.Finance.Today.Expense[(int)LedgerCategory.DeliveryCharges]);

        // Ordering again the same day joins the same lorry, and what is on order is not ordered twice.
        Assert.Equal(0, sim.Stock.OrderToFill().Cases);
        Assert.True(sim.Stock.OrderCases(beans, 1).Ok);
        Assert.Single(sim.Market.Deliveries);
        int ordered = delivery.Cases * 12;

        // Next morning it arrives and waits at the kerb until somebody fetches it.
        sim.AdvanceMinutes(GameClock.MinutesPerDay + 4 * 60);
        Assert.Equal(DeliveryStatus.Arrived, delivery.Status);
        int delivered = delivery.Cases * 12;
        Assert.True(delivered <= ordered);
        Assert.Equal(0, sim.Stock.OnOrderUnits(beans));
        Assert.Equal(delivered, sim.Stock.GoodsInUnits(beans));
        Assert.Equal(0, sim.Stock.WarehouseUnits(beans));

        Employee hand = sim.Staff.Hire(sim.Staff.Applicants.First(a => a.Role == StaffRole.WarehouseAssistant).Id, "open")!;
        for (int i = 0; i < 240 && sim.Stock.WarehouseUnits(beans) < delivered; i++) sim.AdvanceMinutes(1);
        Assert.Equal(delivered, sim.Stock.WarehouseUnits(beans));
        Assert.Equal(0, sim.Stock.TotalGoodsInUnits);
        Assert.Equal(delivered, sim.Staff.PutAwayUnitsToday);
        Assert.Equal(0, hand.CarriedUnits);
    }

    [Fact]
    public void AStackerFetchesTheDeliveryWhenThereIsNoWarehouseAssistant()
    {
        (Simulation sim, _) = DeliveredShop();
        int beans = sim.Registry.Products.IndexOf("beans");
        Employee stacker = sim.Staff.Hire(sim.Staff.Applicants.First(a => a.Role == StaffRole.ShelfStacker).Id, "open")!;
        sim.Staff.SetDaysOff(stacker.Id, DayOfWeek.Saturday, DayOfWeek.Sunday);
        sim.Stock.OrderToFill();
        sim.AdvanceMinutes(GameClock.MinutesPerDay + 8 * 60);
        Assert.True(sim.Stock.ShelfUnits(beans) > 0, "the stacker put the delivery away and then filled the shelf");
        Assert.Equal(0, sim.Stock.TotalGoodsInUnits);
    }

    [Fact]
    public void SuppliersDifferInPriceSpeedAndTerms()
    {
        (Simulation sim, _) = DeliveredShop();
        var cat = sim.Registry.Products;
        int beans = cat.IndexOf("beans"), grocery = cat[beans].Department;
        MarketSystem m = sim.Market;
        int usual = m.PreferredSupplier(grocery);
        int quick = Enumerable.Range(0, m.Suppliers.Count).First(i => m.Suppliers[i].LeadDays == 0);
        int specialist = Enumerable.Range(0, m.Suppliers.Count).First(i => m.Suppliers[i].Departments.Length > 0);
        Assert.False(m.SetPreferredSupplier(grocery, specialist));           // they do not sell this
        long normal = sim.Stock.CostPrice(beans);
        Assert.Equal(m.CostFrom(beans, usual), normal);

        Assert.True(m.SetPreferredSupplier(grocery, quick));
        Assert.True(sim.Stock.CostPrice(beans) > normal);
        sim.AdvanceMinutes(120);                                             // 08:00
        Assert.True(sim.Stock.OrderCases(beans, 1).Ok);
        Delivery d = Assert.Single(m.Deliveries);
        Assert.Equal(quick, d.Supplier);
        sim.AdvanceMinutes(SupplierDef.SameDayMinutes + 1);
        Assert.NotEqual(DeliveryStatus.Ordered, d.Status == DeliveryStatus.Ordered && d.Late ? DeliveryStatus.Arrived : d.Status);
        Assert.True(m.LorryPresent || d.Late);

        // A contract takes 6% off for four weeks, for a fee.
        long balance = sim.Finance.Balance, dear = sim.Stock.CostPrice(beans);
        Assert.True(m.SignContract(quick));
        Assert.Equal(balance - SupplierDef.ContractFeePence, sim.Finance.Balance);
        Assert.True(sim.Stock.CostPrice(beans) < dear);
        Assert.False(m.SignContract(quick));
        sim.AdvanceMinutes(GameClock.MinutesPerDay * (SupplierDef.ContractDays + 1));
        Assert.False(m.HasContract(quick));
    }

    [Fact]
    public void ASmallOrderPaysASurcharge()
    {
        (Simulation sim, _) = DeliveredShop();
        int beans = sim.Registry.Products.IndexOf("beans");
        Assert.True(sim.Stock.OrderCases(beans, 1).Ok);                      // about £5 of goods against a £250 minimum
        Delivery d = Assert.Single(sim.Market.Deliveries);
        sim.AdvanceMinutes(GameClock.MinutesPerDay * 2 + 5 * 60);
        Assert.Equal(DeliveryStatus.Arrived, d.Status);
        Assert.True(d.SmallOrder);
        long charges = sim.Finance.History.Sum(day => day.Expense[(int)LedgerCategory.DeliveryCharges]);
        Assert.Equal(d.FeePence + SupplierDef.SmallOrderChargePence, charges);
    }

    [Fact]
    public void EventsMoveCostsFootfallAndSuppliers()
    {
        (Simulation sim, _) = DeliveredShop();
        var cat = sim.Registry.Products;
        MarketSystem m = sim.Market;
        int beans = cat.IndexOf("beans");
        long cost = sim.Stock.CostPrice(beans);
        double footfall = sim.Customers.DemandFactor;

        Assert.True(m.StartEvent("fuel_crisis", sim.Clock.Day));
        Assert.False(m.StartEvent("fuel_crisis", sim.Clock.Day));            // already happening
        Assert.True(sim.Stock.CostPrice(beans) > cost);
        Assert.Equal(m.Suppliers[0].DeliveryFeePence * 2, m.DeliveryFee(0));
        Assert.True(sim.Customers.DemandFactor < footfall);

        Assert.True(m.StartEvent("extreme_weather", sim.Clock.Day));
        Assert.True(sim.Customers.DemandFactor < footfall * 0.7);
        sim.Stock.OrderCases(beans, 1);
        Delivery d = Assert.Single(m.Deliveries);
        Assert.True(d.DueAt > 2 * GameClock.MinutesPerDay, "bad weather adds a day to the delivery");

        Assert.True(m.StartEvent("inflation", sim.Clock.Day));
        Assert.Equal(1.03, m.Inflation, 3);

        Assert.True(m.StartEvent("supplier_failure", sim.Clock.Day));
        int closed = Enumerable.Range(0, m.Suppliers.Count).Single(m.IsClosed);
        Assert.True(m.Suppliers[closed].Departments.Length > 0, "only specialists fail");
        Assert.Contains(m.News, n => n.Text.Contains(m.Suppliers[closed].Name));

        // Events end, and prices settle again.
        sim.AdvanceMinutes(GameClock.MinutesPerDay * 30);
        Assert.DoesNotContain(m.Events, e => e.StartDay == 0);
        Assert.Contains(m.News, n => n.Text == $"{m.Suppliers[closed].Name} is trading again.");
    }

    [Fact]
    public void ARecallTakesTheProductOffTheShelvesAndRefundsIt()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop();
        var cat = sim.Registry.Products;
        int before = CustomerTests.UnitsInStore(sim);
        long balance = sim.Finance.Balance;
        Assert.True(sim.Market.StartEvent("product_recall", sim.Clock.Day));
        int after = CustomerTests.UnitsInStore(sim);
        Assert.True(after < before);
        Assert.True(sim.Finance.Balance > balance);
        Assert.Equal(1, Enumerable.Range(0, cat.Count).Count(i => sim.Stock.IsRanged(i) && sim.Stock.ShelfUnits(i) + sim.Stock.WarehouseUnits(i) == 0));
    }

    [Fact]
    public void CheaperPricesWinShoppersFromCompetitors()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop();
        var cat = sim.Registry.Products;
        MarketSystem m = sim.Market;
        Assert.Equal(5, m.Competitors.Count);
        m.RefreshDemand();
        double share = m.MarketShare, footfall = sim.Customers.DemandFactor;
        Assert.Equal(1.0, m.PlayerPriceIndex, 3);
        Assert.InRange(footfall, 0.95, 1.05);

        for (int i = 0; i < cat.Count; i++) sim.Stock.SetRetailPrice(i, cat[i].RrpPence * 85 / 100);
        m.RefreshDemand();
        Assert.True(m.PlayerPriceIndex < 0.9);
        Assert.True(m.MarketShare > share);
        Assert.True(sim.Customers.DemandFactor > footfall * 1.1);

        for (int i = 0; i < cat.Count; i++) sim.Stock.SetRetailPrice(i, cat[i].RrpPence * 130 / 100);
        m.RefreshDemand();
        Assert.True(sim.Customers.DemandFactor < footfall * 0.8);
    }

    [Fact]
    public void ALoanIsRepaidALittleEveryDayWithInterest()
    {
        Simulation sim = Paying(5_000_00);
        LoanOffer offer = LoanOffer.All[0];
        Loan loan = sim.Finance.TakeLoan(offer, sim.Clock.Day)!;
        Assert.Equal(5_000_00 + offer.AmountPence, sim.Finance.Balance);
        Assert.Equal(offer.AmountPence, sim.Finance.Today.Income[(int)LedgerCategory.LoanDrawn]);
        sim.AdvanceMinutes(GameClock.MinutesPerDay);
        DayLedger first = sim.Finance.History[0];
        long interest = (long)Math.Round(offer.AmountPence * offer.Apr / 365.0);
        Assert.Equal(interest, first.Expense[(int)LedgerCategory.LoanInterest]);
        Assert.Equal(offer.DailyRepaymentPence, first.Expense[(int)LedgerCategory.LoanCapital]);
        Assert.Equal(offer.AmountPence - offer.DailyRepaymentPence, loan.OutstandingPence);

        // Capital repaid is not a cost against profit; interest is.
        Assert.True(first.OperatingCosts >= interest);
        Assert.True(first.OperatingCosts < offer.DailyRepaymentPence);

        long owed = loan.OutstandingPence, balance = sim.Finance.Balance;
        Assert.True(sim.Finance.RepayLoan(loan.Id));
        Assert.Equal(balance - owed, sim.Finance.Balance);
        Assert.Empty(sim.Finance.Loans);

        // The bank will only lend so much.
        while (sim.Finance.CanBorrow(LoanOffer.All[3])) Assert.NotNull(sim.Finance.TakeLoan(LoanOffer.All[3], sim.Clock.Day));
        Assert.Null(sim.Finance.TakeLoan(LoanOffer.All[3], sim.Clock.Day));
        Assert.True(sim.Finance.TotalBorrowedPence <= Finance.MaxBorrowingPence);
    }

    [Fact]
    public void TheBillsComeEveryMidnight()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop(stock: false);
        DailyOverheads bills = sim.Overheads;
        Assert.True(bills.RentPence > 0 && bills.RatesPence > 0 && bills.UtilitiesPence > 0 && bills.InsurancePence > 0);
        long balance = sim.Finance.Balance;
        sim.AdvanceMinutes(GameClock.MinutesPerDay);
        Assert.Equal(balance - bills.Total, sim.Finance.Balance);
        DayLedger day = sim.Finance.History[0];
        Assert.Equal(bills.RentPence, day.Expense[(int)LedgerCategory.Rent]);
        Assert.Equal(bills.UtilitiesPence, day.Expense[(int)LedgerCategory.Utilities]);
        Assert.Equal(-bills.Total, day.NetProfit);
    }

    [Fact]
    public void ProfitIsSalesLessWhatTheGoodsCost()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop();
        Customer shopper = sim.Customers.Enter(CustomerProfile.All.First(p => p.Type == CustomerType.WeeklyShopper))!;
        sim.AdvanceMinutes(120);
        Assert.True(shopper.PaidPence > 0);
        DayLedger today = sim.Finance.Today;
        Assert.True(today.CostOfSales > 0 && today.CostOfSales < shopper.PaidPence);
        Assert.Equal(shopper.PaidPence - today.CostOfSales, today.NetProfit);
    }

    [Fact]
    public void TheBankCallsInTheDebtAfterAWeekBeyondTheOverdraft()
    {
        Simulation sim = Paying(-Finance.OverdraftLimitPence - 1_00);
        bool told = false;
        sim.Finance.WentBankrupt += () => told = true;
        sim.AdvanceMinutes(GameClock.MinutesPerDay * (Finance.DaysToBankruptcy - 1));
        Assert.False(sim.Finance.Bankrupt);
        Assert.Equal(Finance.DaysToBankruptcy - 1, sim.Finance.DaysOverLimit);
        sim.AdvanceMinutes(GameClock.MinutesPerDay);
        Assert.True(sim.Finance.Bankrupt && told);
        sim.Finance.ContinueAsSandbox();
        Assert.False(sim.Finance.Bankrupt);
        Assert.True(sim.Finance.UnlimitedMoney && sim.Finance.Balance >= 0);
    }

    [Fact]
    public void TheEconomySurvivesSavingAndABiggerPlot()
    {
        (Simulation sim, _) = DeliveredShop();
        var cat = sim.Registry.Products;
        int beans = cat.IndexOf("beans"), grocery = cat[beans].Department;
        Assert.True(sim.Market.SetPreferredSupplier(grocery, 2));
        Assert.True(sim.Market.SignContract(2));
        sim.Stock.OrderToFill();
        sim.Finance.TakeLoan(LoanOffer.All[1], sim.Clock.Day);
        sim.Market.StartEvent("strike", sim.Clock.Day);
        int onOrder = sim.Stock.OnOrderUnits(beans);
        Assert.True(onOrder > 0);

        Simulation loaded = SaveSystem.Load(SaveSystem.Save(sim, "Test", DateTime.UtcNow), TestWorld.Registry()).Simulation;
        Assert.False(loaded.Market.InstantDeliveries);
        Assert.Equal(2, loaded.Market.PreferredSupplier(grocery));
        Assert.True(loaded.Market.HasContract(2));
        Assert.True(loaded.Market.IsActive("strike"));
        Assert.Equal(onOrder, loaded.Stock.OnOrderUnits(beans));
        Assert.Equal(sim.Market.Deliveries[0].DueAt, Assert.Single(loaded.Market.Deliveries).DueAt);
        Assert.Equal(sim.Stock.CostPrice(beans), loaded.Stock.CostPrice(beans));
        Assert.Equal(sim.Finance.Balance, loaded.Finance.Balance);
        Loan loan = Assert.Single(loaded.Finance.Loans);
        Assert.Equal(LoanOffer.All[1].AmountPence, loan.OutstandingPence);
        Assert.NotEmpty(loaded.Market.News);

        // The lorry still turns up in the loaded game.
        loaded.AdvanceMinutes(GameClock.MinutesPerDay * 8);
        Assert.True(loaded.Stock.GoodsInUnits(beans) > 0);

        Simulation bigger = sim.WithExpandedPlot(0, 8, 0, 0);
        Assert.Equal(2, bigger.Market.PreferredSupplier(grocery));
        Assert.Equal(onOrder, bigger.Stock.OnOrderUnits(beans));
        Assert.Single(bigger.Market.Deliveries);
        bigger.AdvanceMinutes(GameClock.MinutesPerDay * 8);
        Assert.True(bigger.Stock.GoodsInUnits(beans) > 0);
    }
}
