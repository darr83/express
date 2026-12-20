using System;
using System.Linq;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Persistence;
using SupermarketTycoon.Core.Products;
using SupermarketTycoon.Core.Stock;
using SupermarketTycoon.Core.Time;
using Xunit;

namespace SupermarketTycoon.Core.Tests;

public class ProductCatalogTests
{
    [Fact]
    public void ProductsAreIndexedByDepartmentAndSubgroup()
    {
        ProductCatalog c = TestWorld.Registry().Products;
        Assert.Equal(2, c.Departments.Count);
        Assert.Equal(4, c.Count);
        int cola = c.IndexOf("cola_can");
        Assert.Equal("Cola", c.Subgroups[c[cola].Subgroup].Name);
        Assert.Equal(2, c.Subgroups[c[cola].Subgroup].Products.Count);
        Assert.Equal("Fizz Cola 330 ml".Replace("Fizz ", ""), c[cola].DisplayName);
        Assert.True(ProductCatalog.IsValidEan13(c[cola].Barcode));
        Assert.Equal(Definitions.TemperatureClass.Chilled, c[c.IndexOf("milk")].Storage);
    }

    [Fact]
    public void BadDataIsReportedWithItsSource()
    {
        var c = new ProductCatalog();
        var e = Assert.Throws<ProductDataException>(() => c.AddDepartmentJson(
            """{ "department": "x", "subgroups": ["A"], "products": [ { "id": "p", "subgroup": "B", "dims": [1,1,1], "cost": 1, "rrp": 2, "life": 1 } ] }""", "bad.json"));
        Assert.Contains("bad.json", e.Message);
        Assert.Contains("'p'", e.Message);
    }

    [Fact]
    public void BarcodesHaveCorrectCheckDigits()
    {
        Assert.True(ProductCatalog.IsValidEan13("4006381333931"));
        Assert.False(ProductCatalog.IsValidEan13("4006381333932"));
        Assert.True(ProductCatalog.IsValidEan13(ProductCatalog.MakeBarcode(42)));
    }
}

public class StockTests
{
    private static (Simulation Sim, int Gondola, int Chiller) Store()
    {
        Simulation sim = TestWorld.Sim(30, 24);
        ConstructionSystem c = sim.Construction;
        Assert.True(c.Execute(new PaintFloorCommand(new TileRect(0, 0, 30, 24), 0)).Ok);
        var gondola = new PlaceObjectCommand(TestWorld.Gondola, new CellPos(20, 20), Rotation.R0);
        var chiller = new PlaceObjectCommand(TestWorld.Chiller, new CellPos(40, 20), Rotation.R0);
        Assert.True(c.Execute(gondola).Ok);
        Assert.True(c.Execute(chiller).Ok);
        Assert.True(c.Execute(new PlaceObjectCommand(TestWorld.Racking, new CellPos(60, 60), Rotation.R0)).Ok);
        Assert.True(c.Execute(new PlaceObjectCommand(TestWorld.ColdStore, new CellPos(80, 60), Rotation.R0)).Ok);
        return (sim, gondola.ObjectId, chiller.ObjectId);
    }

    [Fact]
    public void CapacityComesFromRealSizes()
    {
        (Simulation sim, int gondola, _) = Store();
        ProductCatalog cat = sim.Registry.Products;
        int beans = cat.IndexOf("beans"), big = cat.IndexOf("cola_big");
        // Shelf 0.4 m deep, 0.30 m clear: tins 75 mm deep, 110 mm tall -> 5 rows, 2 high = 10 per facing.
        Assert.True(sim.Stock.Allocate(gondola, 0, beans, 4).Ok);
        Assert.Equal(40, sim.Stock.ShelfCapacity(beans));
        // A 330 mm bottle only fits the 0.35 m top shelf.
        Assert.Equal(StockError.TooTall, sim.Stock.Allocate(gondola, 0, big, 1).Error);
        Assert.True(sim.Stock.Allocate(gondola, 2, big, 2).Ok);
        // 0.94 m of shelf: 4 tins use 316 mm, so 7 more fit and an 8th does not.
        Assert.Equal(7, sim.Stock.FreeFacings(gondola, 0, beans));
        Assert.Equal(StockError.ShelfFull, sim.Stock.Allocate(gondola, 0, beans, 8).Error);
        // The back of a double-sided unit is planned separately.
        Assert.True(sim.Stock.Allocate(gondola, 3, beans, 2).Ok);
        Assert.Equal(60, sim.Stock.ShelfCapacity(beans));
    }

    [Fact]
    public void TemperatureMustMatch()
    {
        (Simulation sim, int gondola, int chiller) = Store();
        ProductCatalog cat = sim.Registry.Products;
        Assert.Equal(StockError.WrongTemperature, sim.Stock.Allocate(gondola, 0, cat.IndexOf("milk"), 1).Error);
        Assert.True(sim.Stock.CanAllocate(chiller, 1, cat.IndexOf("cola_can"), 1).Ok);   // ambient drinks may be sold cold
        var freezer = new Definitions.EquipmentDef { Id = "f", DisplayName = "F", Category = Definitions.BuildCategory.Refrigeration, WidthCells = 4, DepthCells = 4, Temperature = Definitions.TemperatureClass.Frozen };
        Assert.False(StoreStock.TemperatureSuits(cat[cat.IndexOf("beans")], freezer));
        Assert.False(StoreStock.TemperatureSuits(cat[cat.IndexOf("milk")], freezer));
        Assert.True(sim.Stock.Allocate(chiller, 0, cat.IndexOf("milk"), 3).Ok);
    }

    [Fact]
    public void OrderingCostsMoneyAndNeedsStorage()
    {
        (Simulation sim, int gondola, _) = Store();
        ProductCatalog cat = sim.Registry.Products;
        int beans = cat.IndexOf("beans"), milk = cat.IndexOf("milk");
        long before = sim.Finance.Balance;
        Assert.True(sim.Stock.OrderCases(beans, 3).Ok);
        Assert.Equal(36, sim.Stock.WarehouseUnits(beans));
        Assert.Equal(before - 3 * 12 * 40, sim.Finance.Balance);
        Assert.Equal(3 * 12 * 40, sim.Finance.Today.Expense[(int)LedgerCategory.StockPurchases]);
        Assert.Equal(StockError.WarehouseFull, sim.Stock.OrderCases(beans, 8).Error);
        Assert.Equal(StockError.WarehouseFull, sim.Stock.OrderCases(milk, 7).Error);
        Assert.True(sim.Stock.OrderCases(milk, 6).Ok);

        sim.Stock.Allocate(gondola, 0, beans, 2);
        Assert.Equal(20, sim.Stock.RestockFixture(gondola));
        Assert.Equal(16, sim.Stock.WarehouseUnits(beans));
        Assert.Equal(20, sim.Stock.ShelfUnits(beans));
        Assert.Equal(3, sim.Stock.TakeFromShelf(gondola, 0, beans, 3));
        Assert.Equal(17, sim.Stock.ShelfUnits(beans));
        Assert.Equal(36 * 40 - 3 * 40 + 36 * 80, sim.Stock.StockValue());
    }

    [Fact]
    public void WithoutMoneyNothingIsOrdered()
    {
        Simulation sim = new(TestWorld.Registry(), new GameSettings { PlotWidthTiles = 20, PlotDepthTiles = 20, StartingMoneyPence = 100, FreeConstruction = true, InstantDeliveries = true });
        Assert.True(sim.Construction.Execute(new PaintFloorCommand(new TileRect(0, 0, 20, 20), 0)).Ok);
        Assert.True(sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Racking, new CellPos(8, 8), Rotation.R0)).Ok);
        Assert.Equal(StockError.NotEnoughMoney, sim.Stock.OrderCases(0, 1).Error);
        Assert.Equal(0, sim.Stock.WarehouseUnits(0));
        Assert.Equal(100, sim.Finance.Balance);
    }

    [Fact]
    public void OldStockSellsFirstAndExpires()
    {
        (Simulation sim, _, int chiller) = Store();
        ProductCatalog cat = sim.Registry.Products;
        int milk = cat.IndexOf("milk");
        sim.Stock.Allocate(chiller, 0, milk, 4);               // 3 rows x 1 high x 4 = 12
        sim.Stock.OrderCases(milk, 1);                          // 6 units, expire on day 8
        sim.Stock.RestockFixture(chiller);
        sim.AdvanceMinutes(GameClock.MinutesPerDay * 3);        // day 3
        sim.Stock.OrderCases(milk, 1);                          // 6 more, expire on day 11
        sim.Stock.RestockFixture(chiller);
        Assert.Equal(12, sim.Stock.ShelfUnits(milk));
        sim.Stock.TakeFromShelf(chiller, 0, milk, 4);           // the oldest go first
        sim.AdvanceMinutes(GameClock.MinutesPerDay * 6);        // day 9: the first delivery is out of date
        Assert.Equal(6, sim.Stock.ShelfUnits(milk));
        Assert.Equal(2, sim.Stock.WastedUnits);
        // Written off at the wholesale price of the day, which moves a little from the catalogue's 80p.
        Assert.InRange(sim.Finance.History.Sum(d => d.Expense[(int)LedgerCategory.Waste]), 2 * 68, 2 * 92);
    }

    [Fact]
    public void DeletingAShelfReturnsItsStockAndUndoRestoresThePlan()
    {
        (Simulation sim, int gondola, _) = Store();
        int beans = sim.Registry.Products.IndexOf("beans");
        sim.Stock.Allocate(gondola, 0, beans, 2);
        sim.Stock.OrderCases(beans, 2);
        sim.Stock.RestockFixture(gondola);
        Assert.True(sim.Construction.Execute(new RemoveObjectCommand(gondola)).Ok);
        Assert.Equal(24, sim.Stock.WarehouseUnits(beans));
        Assert.Equal(0, sim.Stock.ShelfCapacity(beans));
        Assert.True(sim.Construction.Undo());
        Assert.Equal(20, sim.Stock.ShelfCapacity(beans));
        Assert.Equal(0, sim.Stock.ShelfUnits(beans));
        Assert.Equal(20, sim.Stock.RestockFixture(gondola));
    }

    [Fact]
    public void AutoFillPlansEveryShelf()
    {
        (Simulation sim, int gondola, _) = Store();
        ProductCatalog cat = sim.Registry.Products;
        int placed = sim.Stock.AutoFill(gondola, 0);
        Assert.True(placed >= 6);
        FixtureStock f = sim.Stock.FixtureOf(gondola)!;
        Assert.All(f.Shelves, shelf => Assert.NotEmpty(shelf));
        // The tall bottle is only ever on a top shelf.
        int big = cat.IndexOf("cola_big");
        for (int shelf = 0; shelf < f.Shelves.Length; shelf++)
            if (shelf % 3 != 2) Assert.DoesNotContain(f.Shelves[shelf], x => x.Product == big);
    }

    [Fact]
    public void SaveKeepsClockMoneyPricesAndStock()
    {
        (Simulation sim, int gondola, int chiller) = Store();
        ProductCatalog cat = sim.Registry.Products;
        int beans = cat.IndexOf("beans"), milk = cat.IndexOf("milk");
        sim.Stock.Allocate(gondola, 0, beans, 3);
        sim.Stock.Allocate(chiller, 1, milk, 2);
        sim.Stock.OrderCases(beans, 4);
        sim.Stock.OrderCases(milk, 2);
        sim.Stock.RestockAll();
        sim.Stock.SetRetailPrice(beans, 95);
        sim.AdvanceMinutes(GameClock.MinutesPerDay * 2 + 90);

        LoadResult loaded = SaveSystem.Load(SaveSystem.Save(sim, "x", DateTime.UtcNow), TestWorld.Registry());
        Assert.Empty(loaded.Warnings);
        Simulation s = loaded.Simulation;
        Assert.Equal(2, s.Clock.Day);
        Assert.Equal(sim.Clock.MinuteOfDay, s.Clock.MinuteOfDay, 3);
        Assert.Equal(sim.Finance.Balance, s.Finance.Balance);
        Assert.Equal(3, s.Finance.History.Count);
        Assert.Equal(95, s.Stock.RetailPrice(beans));
        Assert.Equal(sim.Stock.ShelfUnits(beans), s.Stock.ShelfUnits(beans));
        Assert.Equal(sim.Stock.WarehouseUnits(beans), s.Stock.WarehouseUnits(beans));
        Assert.Equal(sim.Stock.ShelfUnits(milk), s.Stock.ShelfUnits(milk));
        Assert.Equal(sim.Stock.FixtureOf(chiller)!.Shelves[1][0].Stock.EarliestExpiry, s.Stock.FixtureOf(chiller)!.Shelves[1][0].Stock.EarliestExpiry);
    }

    [Fact]
    public void ExpandingThePlotKeepsStockAndMoney()
    {
        (Simulation sim, int gondola, _) = Store();
        int beans = sim.Registry.Products.IndexOf("beans");
        sim.Stock.Allocate(gondola, 0, beans, 3);
        sim.Stock.OrderCases(beans, 4);
        sim.Stock.RestockAll();
        sim.AdvanceMinutes(GameClock.MinutesPerDay);
        Simulation bigger = sim.WithExpandedPlot(8, 0, 0, 0);
        Assert.Equal(sim.Finance.Balance, bigger.Finance.Balance);
        Assert.Equal(30, bigger.Stock.ShelfUnits(beans));
        Assert.Equal(18, bigger.Stock.WarehouseUnits(beans));
        Assert.Equal(1, bigger.Clock.Day);
        bigger.AdvanceMinutes(GameClock.MinutesPerDay);
        Assert.Equal(3, bigger.Finance.History.Count);   // the day rolled over exactly once
        Assert.Equal(0, bigger.Stock.RestockFixture(gondola));   // the shelf is still full
    }

    [Fact]
    public void OrderToFillBuysJustEnoughCases()
    {
        (Simulation sim, int gondola, _) = Store();
        int beans = sim.Registry.Products.IndexOf("beans");
        sim.Stock.Allocate(gondola, 0, beans, 3);
        int capacity = sim.Stock.ShelfCapacity(beans), size = sim.Registry.Products[beans].CaseSize;
        int expected = (capacity + size - 1) / size;
        Assert.Equal(expected, sim.Stock.CasesToFill(beans));
        (int cases, long cost, StockError problem) = sim.Stock.OrderToFill();
        Assert.Equal(expected, cases);
        Assert.Equal(StockError.None, problem);
        Assert.Equal(sim.Settings.StartingMoneyPence - cost, sim.Finance.Balance);
        Assert.Equal(0, sim.Stock.CasesToFill(beans));
        Assert.Equal(capacity, sim.Stock.RestockAll());
        Assert.Equal((0, 0L, StockError.None), sim.Stock.OrderToFill(sim.Stock.ProductsOn(gondola)));
    }
}
