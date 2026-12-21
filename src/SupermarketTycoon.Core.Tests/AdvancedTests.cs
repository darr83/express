using System;
using System.Linq;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Customers;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Operations;
using SupermarketTycoon.Core.Persistence;
using SupermarketTycoon.Core.Staff;
using SupermarketTycoon.Core.Stock;
using SupermarketTycoon.Core.Time;
using Xunit;

namespace SupermarketTycoon.Core.Tests;

public class AdvancedTests
{
    private static Employee Hire(Simulation sim, StaffRole role, string shift = "open")
    {
        Employee e = sim.Staff.Hire(sim.Staff.Applicants.First(a => a.Role == role).Id, shift)!;
        sim.Staff.SetDaysOff(e.Id, DayOfWeek.Saturday, DayOfWeek.Sunday);
        return e;
    }

    private static Customer Visit(Simulation sim, CustomerType type = CustomerType.WeeklyShopper)
    {
        Customer c = sim.Customers.Enter(CustomerProfile.All.First(p => p.Type == type))!;
        sim.AdvanceMinutes(150);
        return c;
    }

    [Fact]
    public void TheCalendarKnowsTheBritishYear()
    {
        Assert.Equal(new DateOnly(2027, 3, 28), Calendar.EasterSunday(2027));
        Assert.Equal(new DateOnly(2028, 4, 16), Calendar.EasterSunday(2028));
        Assert.True(Calendar.For(new DateOnly(2027, 3, 28)).LargeStoresClosed);
        Assert.True(Calendar.For(new DateOnly(2027, 12, 25)).LargeStoresClosed);
        Assert.Equal("Good Friday", Calendar.For(new DateOnly(2027, 3, 26)).Name);
        Assert.Equal("Early May bank holiday", Calendar.For(new DateOnly(2027, 5, 3)).Name);
        Assert.Equal("Summer bank holiday", Calendar.For(new DateOnly(2027, 8, 30)).Name);
        Assert.Equal("Black Friday", Calendar.For(new DateOnly(2027, 11, 26)).Name);
        Assert.False(Calendar.For(new DateOnly(2027, 1, 12)).IsSpecial);
        Assert.True(Calendar.For(new DateOnly(2027, 12, 31)).DemandFactor > 1);
    }

    [Fact]
    public void SundayTradingLawLimitsLargeStoresOnly()
    {
        (Simulation small, _, _, _) = CustomerTests.Shop(stock: false);           // 280 m², not over the limit
        Assert.False(small.Customers.IsLargeStore);
        small.Customers.SetHours(6 * 60, 23 * 60, 7 * 60, 22 * 60);
        Assert.Equal(7 * 60, small.Customers.SundayOpensAt);
        Assert.Equal(22 * 60, small.Customers.SundayClosesAt);

        Simulation big = TestWorld.Sim(40, 30);
        Assert.True(big.Construction.Execute(new PaintFloorCommand(new TileRect(2, 2, 30, 20), 0)).Ok);
        Assert.True(big.Construction.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAroundRect(2, 2, 32, 22), 0)).Ok);
        big.AdvanceMinutes(1);
        Assert.True(big.Customers.IsLargeStore);
        big.Customers.SetHours(6 * 60, 23 * 60, 7 * 60, 22 * 60);
        Assert.Equal(10 * 60, big.Customers.SundayOpensAt);
        Assert.Equal(16 * 60, big.Customers.SundayClosesAt);                       // six hours at most
        Assert.Equal(6 * 60, big.Customers.OpensAt);                              // weekdays are free

        // The sandbox switch lifts the law.
        big.Customers.SundayTradingRules = false;
        big.Customers.SetHours(6 * 60, 23 * 60, 7 * 60, 22 * 60);
        Assert.Equal(22 * 60, big.Customers.SundayClosesAt);
    }

    [Fact]
    public void OffersChangeWhatPeoplePayAndTake()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop();
        var cat = sim.Registry.Products;
        int beans = cat.IndexOf("beans");
        long full = sim.Stock.RetailPrice(beans);
        sim.Stock.SetPromotion(beans, Promotion.QuarterOff);
        Assert.Equal((long)Math.Round(full * 0.75), sim.Stock.SellingPrice(beans));
        sim.Stock.SetPromotion(beans, Promotion.LoyaltyPrice);
        Assert.Equal(full, sim.Stock.SellingPrice(beans));
        Assert.Equal((long)Math.Round(full * 0.9), sim.Stock.SellingPrice(beans, hasCard: true));

        // Buy one get one free: everybody who buys beans leaves with an even number and pays for half.
        sim.Stock.SetPromotion(beans, Promotion.BuyOneGetOneFree);
        int before = sim.Stock.ShelfUnits(beans);
        for (int i = 0; i < 6; i++) sim.Customers.Enter(CustomerProfile.All.First(p => p.Type == CustomerType.WeeklyShopper));
        sim.AdvanceMinutes(180);
        int gone = before - sim.Stock.ShelfUnits(beans);
        Assert.True(gone > 0 && gone % 2 == 0, $"{gone} tins left the shelf");
        Assert.Equal(gone, sim.Stock.SoldToday(beans));
        Assert.Equal(gone, sim.Stock.SoldThisWeek(beans));
        Assert.Equal(1, sim.Stock.PromotionCount);

        // The sales history rolls over at midnight, a day at a time.
        sim.AdvanceMinutes(GameClock.MinutesPerDay);
        Assert.Equal(0, sim.Stock.SoldToday(beans));
        Assert.Equal(gone, sim.Stock.SoldThisWeek(beans));
        sim.AdvanceMinutes(GameClock.MinutesPerDay * 7);
        Assert.Equal(0, sim.Stock.SoldThisWeek(beans));
        Assert.Equal(gone, sim.Stock.SoldEver(beans));
    }

    [Fact]
    public void AdvertisingAndLoyaltyBringPeopleIn()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop();
        double before = sim.Customers.DemandFactor;
        long balance = sim.Finance.Balance;
        CampaignDef radio = CampaignDef.All.First(c => c.Id == "radio");
        Assert.True(sim.Marketing.Start(radio));
        Assert.False(sim.Marketing.Start(radio));                                  // one of each at a time
        Assert.Equal(balance - radio.CostPence, sim.Finance.Balance);
        Assert.Equal(radio.CostPence, sim.Finance.Today.Expense[(int)LedgerCategory.Marketing]);
        Assert.True(sim.Customers.DemandFactor > before * 1.2);
        double one = sim.Customers.DemandFactor;
        Assert.True(sim.Marketing.Start(CampaignDef.All.First(c => c.Id == "leaflets")));
        Assert.True(sim.Customers.DemandFactor > one);
        Assert.True(sim.Customers.DemandFactor < one * 1.08, "campaigns overlap rather than add up");

        sim.AdvanceMinutes(GameClock.MinutesPerDay * 15);
        Assert.Empty(sim.Marketing.Campaigns);

        // The loyalty card: members join as they pay, card holders get the card price, points cost 1%.
        sim.Marketing.SetLoyaltyScheme(true);
        Assert.Equal(0, sim.Customers.CardShare);
        sim.Customers.SetHours(7 * 60, 22 * 60, 10 * 60, 16 * 60);                 // open properly, for a few days
        for (int d = 0; d < 4; d++)
        {
            for (int i = 0; i < 6; i++)
            {
                sim.Stock.OrderToFill();
                sim.Stock.RestockAll();
            }

            sim.AdvanceMinutes(GameClock.MinutesPerDay);
        }

        Assert.True(sim.Marketing.Members > 0, "some customers joined");
        Assert.True(sim.Customers.CardShare > 0 && sim.Customers.CardShare <= MarketingSystem.MaxCardShare);
        Assert.True(sim.Finance.History.Sum(day => day.Expense[(int)LedgerCategory.Marketing]) > radio.CostPence);
        sim.Marketing.SetLoyaltyScheme(false);
        Assert.Equal(0, sim.Marketing.Members);
        Assert.Equal(0, sim.Customers.CardShare);
    }

    [Fact]
    public void ResearchTakesTimeAndThenChangesTheStore()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop(stock: false);
        ResearchDef fast = ResearchDef.Find("fast_checkouts")!;
        long balance = sim.Finance.Balance;
        Assert.True(sim.Research.Start(fast));
        Assert.False(sim.Research.Start(ResearchDef.Find("auto_order")!));         // one at a time
        Assert.Equal(balance - fast.CostPence, sim.Finance.Balance);
        Assert.Equal(1.0, sim.Customers.CheckoutSpeedBonus);
        sim.AdvanceMinutes(GameClock.MinutesPerDay * fast.Days);
        Assert.True(sim.Research.Has("fast_checkouts"));
        Assert.Null(sim.Research.Current);
        Assert.Equal(1.15, sim.Customers.CheckoutSpeedBonus);
        Assert.False(sim.Research.Start(fast));                                    // already done

        // Efficient refrigeration cuts the electricity bill.
        long utilities = sim.Overheads.UtilitiesPence;
        ResearchDef cooling = ResearchDef.Find("efficient_cooling")!;
        Assert.True(sim.Research.Start(cooling));
        sim.AdvanceMinutes(GameClock.MinutesPerDay * cooling.Days);
        Assert.True(sim.Overheads.UtilitiesPence < utilities);

        // Automatic reordering orders what the shelves need at five in the morning.
        var cat = sim.Registry.Products;
        int gondola = sim.Building.Objects.Values.First(o => sim.Building.DefOf(o).Id == "gondola").Id;
        Assert.True(sim.Stock.Allocate(gondola, 1, cat.IndexOf("beans"), 6).Ok);
        ResearchDef auto = ResearchDef.Find("auto_order")!;
        Assert.True(sim.Research.Start(auto));
        Assert.Equal(0, sim.Stock.WarehouseUnits(cat.IndexOf("beans")));
        sim.AdvanceMinutes(GameClock.MinutesPerDay * (auto.Days + 1));
        Assert.True(sim.Stock.WarehouseUnits(cat.IndexOf("beans")) > 0);
    }

    [Fact]
    public void ACounterOnlySellsWithItsStaffBehindIt()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop(stock: false);
        var cat = sim.Registry.Products;
        var place = new PlaceObjectCommand(TestWorld.MeatCounter, new CellPos(40, 60), Rotation.R0);
        Assert.True(sim.Construction.Execute(place).Ok);
        int milk = cat.IndexOf("milk");
        Assert.True(sim.Stock.Allocate(place.ObjectId, 0, milk, 4).Ok);
        sim.Stock.OrderToFill();
        sim.Stock.RestockAll();
        Assert.True(sim.Stock.ShelfUnits(milk) > 0);
        sim.AdvanceMinutes(1);
        Assert.Contains(place.ObjectId, sim.Customers.UnstaffedCounters);

        int stocked = sim.Stock.ShelfUnits(milk);
        for (int i = 0; i < 5; i++) Visit(sim);
        Assert.Equal(stocked, sim.Stock.ShelfUnits(milk));
        Assert.True(sim.Customers.Today.LostSales[(int)LostSaleReason.CounterClosed] > 0);
        Assert.Equal(sim.Customers.IsOpenNow, sim.Alerts().Any(a => a.Contains("nobody serving")));

        Employee butcher = Hire(sim, StaffRole.Butcher);
        sim.AdvanceMinutes(60);
        Assert.True(butcher.AtPost && butcher.PostId == place.ObjectId, butcher.Activity);
        Assert.DoesNotContain(place.ObjectId, sim.Customers.UnstaffedCounters);
        for (int i = 0; i < 6; i++) Visit(sim);
        Assert.True(sim.Stock.ShelfUnits(milk) < stocked, "people buy from the counter once it is staffed");
    }

    [Fact]
    public void ABakerBakesWhatTheShelvesAreShortOf()
    {
        (Simulation sim, int gondola, _, _) = CustomerTests.Shop(stock: false);
        var cat = sim.Registry.Products;
        int rolls = cat.IndexOf("rolls");
        Assert.True(StaffSystem.IsBakedInStore(cat, cat[rolls]));
        Assert.False(StaffSystem.IsBakedInStore(cat, cat[cat.IndexOf("beans")]));
        Assert.True(sim.Stock.Allocate(gondola, 0, rolls, 3).Ok);
        Assert.True(sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Oven, new CellPos(40, 60), Rotation.R0)).Ok);
        Employee baker = Hire(sim, StaffRole.Baker);
        long spent = sim.Finance.Today.Expense[(int)LedgerCategory.StockPurchases];
        sim.AdvanceMinutes(150);
        Assert.True(baker.AtPost, baker.Activity);
        int baked = sim.Staff.BakedUnitsToday;
        Assert.True(baked > 0 && baked <= sim.Stock.ShelfCapacity(rolls), $"baked {baked}");
        Assert.Equal(baked, sim.Stock.WarehouseUnits(rolls) + sim.Stock.ShelfUnits(rolls));
        long ingredients = sim.Finance.Today.Expense[(int)LedgerCategory.StockPurchases] - spent;
        Assert.InRange(ingredients, (long)(baked * sim.Stock.CostPrice(rolls) * 0.3), (long)(baked * sim.Stock.CostPrice(rolls) * 0.4));
        Assert.True(sim.Finance.Today.CostOfSales < 0, "the saving is taken as profit");
        Assert.True(sim.Staff.BakeryRunning);
        Assert.Equal(0, sim.Stock.CasesToFill(rolls));                             // baked here, so never ordered in
    }

    [Fact]
    public void ShopliftersAreStoppedByAGuard()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop();
        sim.Shoplifting = true;
        sim.ApplyModifiers();
        Assert.Equal(0.012, sim.Customers.TheftChance, 4);
        sim.Customers.TheftChance = 1.0;                                           // everyone tries it
        long waste = sim.Finance.Today.Expense[(int)LedgerCategory.Waste];
        Customer thief = Visit(sim);
        Assert.Equal(0, thief.PaidPence);
        Assert.True(sim.Customers.Today.StolenUnits > 0);
        Assert.True(sim.Finance.Today.Expense[(int)LedgerCategory.Waste] > waste);
        Assert.Equal(0, sim.Finance.Today.Transactions);

        Hire(sim, StaffRole.Security);
        sim.AdvanceMinutes(60);
        Assert.True(sim.Customers.GuardOnDuty);
        for (int i = 0; i < 4; i++)
        {
            sim.Stock.OrderToFill();
            sim.Stock.RestockAll();
        }

        sim.Customers.TheftChance = 1.0;
        int stolen = sim.Customers.Today.StolenUnits, units = CustomerTests.UnitsInStore(sim);
        long wasted = sim.Stock.WastedUnits;
        for (int i = 0; i < 12; i++) sim.Customers.Enter(CustomerProfile.All.First(p => p.Type == CustomerType.WeeklyShopper));
        for (int i = 0; i < 120 && sim.Customers.Customers.Count > 0; i++) sim.AdvanceMinutes(1);
        Assert.Empty(sim.Customers.Customers);
        Assert.True(sim.Customers.Today.ThievesCaught >= 5, $"caught {sim.Customers.Today.ThievesCaught}");
        // Only what got past the guard is gone, apart from chilled goods that cannot go back on sale.
        Assert.Equal(units - CustomerTests.UnitsInStore(sim), sim.Customers.Today.StolenUnits - stolen + sim.Stock.WastedUnits - wasted);
    }

    [Fact]
    public void NobodyApprovesAlcoholAtSelfServiceWithoutStaff()
    {
        (Simulation sim, int gondola, _, _) = CustomerTests.Shop(stock: false);
        var cat = sim.Registry.Products;
        int lager = cat.IndexOf("lager");
        Assert.True(sim.Stock.Allocate(gondola, 2, lager, 6).Ok);
        sim.Stock.OrderToFill();
        sim.Stock.RestockAll();
        int stocked = CustomerTests.UnitsInStore(sim);
        for (int i = 0; i < 6; i++) sim.Customers.Enter(CustomerProfile.All.First(p => p.Type == CustomerType.WeeklyShopper));
        sim.AdvanceMinutes(200);
        Assert.True(sim.Customers.Today.AgeRefusals > 0);
        Assert.Equal(0, sim.Stock.SoldToday(lager));
        Assert.Equal(stocked, CustomerTests.UnitsInStore(sim));                    // the cans went back

        Hire(sim, StaffRole.Manager);
        sim.AdvanceMinutes(90);
        Assert.True(sim.Customers.StaffOnFloor > 0);
        for (int i = 0; i < 6; i++) sim.Customers.Enter(CustomerProfile.All.First(p => p.Type == CustomerType.WeeklyShopper));
        sim.AdvanceMinutes(200);
        Assert.True(sim.Stock.SoldToday(lager) > 0);
    }

    [Fact]
    public void ABrokenTillServesNobodyAndABrokenChillerLosesItsStock()
    {
        (Simulation sim, _, int chiller, int till) = CustomerTests.Shop();
        var cat = sim.Registry.Products;
        int milk = cat.IndexOf("milk");
        int events = 0;
        sim.Maintenance.BrokeDown += _ => events++;
        Assert.False(sim.Maintenance.Break(sim.Building.Objects.Values.First(o => sim.Building.DefOf(o).Id == "gondola").Id));   // nothing in a shelf to go wrong
        Assert.True(sim.Maintenance.Break(till));
        Assert.True(sim.Maintenance.Break(chiller));
        Assert.Equal(2, events);
        sim.AdvanceMinutes(1);
        Assert.False(sim.Customers.Lanes[till].IsOpen);
        Assert.Equal(2, sim.Alerts().Count(a => a.Contains("broken down")));

        // An engineer costs money and takes two hours.
        long balance = sim.Finance.Balance;
        Assert.True(sim.Maintenance.CallEngineer(till));
        Assert.False(sim.Maintenance.CallEngineer(till));
        Assert.Equal(balance - MaintenanceSystem.EngineerFeePence, sim.Finance.Balance);
        sim.AdvanceMinutes(MaintenanceSystem.EngineerMinutes + 1);
        Assert.False(sim.Maintenance.IsBroken(till));
        Assert.True(sim.Customers.Lanes[till].IsOpen);

        // The chiller was left: after three hours the milk is lost.
        Assert.True(sim.Stock.ShelfUnits(milk) > 0);
        sim.AdvanceMinutes(MaintenanceSystem.SpoilAfterMinutes);
        Assert.Equal(0, sim.Stock.ShelfUnits(milk));
        Assert.True(sim.Maintenance.Broken[chiller].Spoiled);

        // A technician on shift mends it without being asked.
        Employee tech = Hire(sim, StaffRole.Maintenance);
        Assert.True(sim.Maintenance.BreakdownFactor < 1.0);
        sim.AdvanceMinutes(GameClock.MinutesPerDay);
        Assert.False(sim.Maintenance.IsBroken(chiller), tech.Activity);
    }

    [Fact]
    public void StaffTakeHolidaysAndCanBePromoted()
    {
        (Simulation sim, _, _, _) = CustomerTests.Shop(stock: false);
        Employee e = Hire(sim, StaffRole.Cleaner);
        Assert.False(sim.Staff.CanPromote(e));                                     // too new
        Assert.True(sim.Staff.BookHoliday(e.Id, sim.Clock.Day + 1, 2));            // Tuesday and Wednesday
        Assert.False(sim.Staff.BookHoliday(e.Id, sim.Clock.Day + 5, 2));
        sim.AdvanceMinutes(GameClock.MinutesPerDay + 6 * 60);
        Assert.Equal(StaffState.OnHoliday, e.State);
        long wages = sim.Finance.Today.Expense[(int)LedgerCategory.Wages];
        Assert.Equal((long)Math.Round(e.WagePence * e.Shift.Hours), wages);        // holiday is paid
        sim.AdvanceMinutes(GameClock.MinutesPerDay * 2);
        Assert.Equal(StaffState.Working, e.State);
        Assert.Equal(-1, e.HolidayFromDay);

        sim.AdvanceMinutes(GameClock.MinutesPerDay * 6);
        e.Skill = 0.6;
        Assert.True(sim.Staff.CanPromote(e));
        int wage = e.WagePence;
        Assert.True(sim.Staff.Promote(e.Id));
        Assert.True(e.Senior && e.WagePence > wage);
        Assert.StartsWith("Senior", e.Title);
        Assert.False(sim.Staff.Promote(e.Id));
    }

    [Fact]
    public void TheAdvancedSystemsSurviveSaving()
    {
        (Simulation sim, _, int chiller, _) = CustomerTests.Shop();
        var cat = sim.Registry.Products;
        int beans = cat.IndexOf("beans");
        sim.Stock.SetPromotion(beans, Promotion.ThreeForTwo);
        Visit(sim);
        sim.Marketing.SetLoyaltyScheme(true);
        sim.Marketing.Start(CampaignDef.All[0]);
        sim.Research.Start(ResearchDef.Find("loss_prevention")!);
        sim.Maintenance.Break(chiller);
        Employee e = Hire(sim, StaffRole.Butcher);
        sim.Staff.BookHoliday(e.Id, sim.Clock.Day + 3, 4);
        sim.Customers.SundayTradingRules = false;
        sim.Customers.SetHours(8 * 60, 20 * 60, 9 * 60, 19 * 60);

        Simulation loaded = SaveSystem.Load(SaveSystem.Save(sim, "Test", DateTime.UtcNow), TestWorld.Registry()).Simulation;
        Assert.Equal(Promotion.ThreeForTwo, loaded.Stock.PromotionOn(beans));
        Assert.Equal(sim.Stock.SoldThisWeek(beans), loaded.Stock.SoldThisWeek(beans));
        Assert.True(loaded.Marketing.LoyaltyScheme);
        Assert.True(loaded.Marketing.IsRunning(CampaignDef.All[0].Id));
        Assert.Equal("loss_prevention", loaded.Research.Current!.Id);
        Assert.True(loaded.Maintenance.IsBroken(chiller));
        Assert.Contains(chiller, loaded.Customers.OutOfOrder);
        Assert.Equal(sim.Clock.Day + 3, loaded.Staff.Find(e.Id)!.HolidayFromDay);
        Assert.False(loaded.Customers.SundayTradingRules);
        Assert.Equal(19 * 60, loaded.Customers.SundayClosesAt);
        Assert.False(loaded.Shoplifting);

        Simulation bigger = sim.WithExpandedPlot(0, 8, 0, 0);
        Assert.Equal(Promotion.ThreeForTwo, bigger.Stock.PromotionOn(beans));
        Assert.True(bigger.Marketing.LoyaltyScheme && bigger.Maintenance.IsBroken(chiller));
        Assert.Equal("loss_prevention", bigger.Research.Current!.Id);
    }
}
