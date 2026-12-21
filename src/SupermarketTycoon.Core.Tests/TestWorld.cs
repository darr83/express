using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Core.Tests;

/// <summary>Builds a small registry and simulation for tests.</summary>
internal static class TestWorld
{
    public static DefinitionRegistry Registry()
    {
        var r = new DefinitionRegistry();
        r.FloorMaterials.Add(new FloorMaterialDef { Id = "vinyl", DisplayName = "Vinyl", Color = "#cccccc" });
        r.FloorMaterials.Add(new FloorMaterialDef { Id = "concrete", DisplayName = "Concrete", Color = "#888888" });
        r.WallMaterials.Add(new WallMaterialDef { Id = "white", DisplayName = "White", Color = "#ffffff", CostPencePerSegment = 50_00 });
        r.WallMaterials.Add(new WallMaterialDef { Id = "brick", DisplayName = "Brick", Color = "#aa5533" });
        // A 5 x 2 cell shelf with a 1 m access zone in front (odd width on purpose, to test rotation).
        r.AddEquipment(new EquipmentDef { Id = "shelf", DisplayName = "Shelf", Category = BuildCategory.Shelving, CostPence = 300_00, WidthCells = 5, DepthCells = 2, ClearanceCells = 4, HeightM = 1.8f });
        // 1 m x 1 m crate with no access zone and no floor needed.
        r.AddEquipment(new EquipmentDef { Id = "crate", DisplayName = "Crate", Category = BuildCategory.WarehouseEquipment, WidthCells = 4, DepthCells = 4, RequiresFloor = false });
        // 2 m x 1 m island freezer reached from both long sides.
        r.AddEquipment(new EquipmentDef { Id = "island", DisplayName = "Island", Category = BuildCategory.Refrigeration, WidthCells = 8, DepthCells = 4, ClearanceCells = 4, BackClearanceCells = 4 });
        // A 1 m chilled cabinet with three shelves, a double-sided ambient gondola, and warehouse storage.
        var shelves = new[] { new ShelfLevelDef(0.2f, 0.4f, 0.05f, 0.30f), new ShelfLevelDef(0.6f, 0.4f, 0.05f, 0.30f), new ShelfLevelDef(1.0f, 0.4f, 0.05f, 0.35f) };
        r.AddEquipment(new EquipmentDef { Id = "chiller", DisplayName = "Chiller", Category = BuildCategory.Refrigeration, WidthCells = 4, DepthCells = 4, ClearanceCells = 4, Temperature = TemperatureClass.Chilled, Shelves = shelves, ShelfWidthM = 0.94f });
        r.AddEquipment(new EquipmentDef { Id = "gondola", DisplayName = "Gondola", Category = BuildCategory.Shelving, WidthCells = 4, DepthCells = 4, ClearanceCells = 4, BackClearanceCells = 4, Shelves = shelves, ShelfWidthM = 0.94f, DoubleSided = true });
        r.AddEquipment(new EquipmentDef { Id = "racking", DisplayName = "Racking", Category = BuildCategory.WarehouseEquipment, WidthCells = 8, DepthCells = 4, StorageCases = 10 });
        r.AddEquipment(new EquipmentDef { Id = "cold_store", DisplayName = "Cold store", Category = BuildCategory.WarehouseEquipment, WidthCells = 8, DepthCells = 4, StorageCases = 6, Temperature = TemperatureClass.Chilled });
        r.AddEquipment(new EquipmentDef { Id = "till", DisplayName = "Till", Category = BuildCategory.Checkout, WidthCells = 4, DepthCells = 4, ClearanceCells = 4, Checkout = CheckoutKind.SelfService, ItemsPerMinute = 5f, PaymentMinutes = 0.5f });
        r.AddEquipment(new EquipmentDef { Id = "slow_till", DisplayName = "Slow till", Category = BuildCategory.Checkout, WidthCells = 4, DepthCells = 4, ClearanceCells = 4, Checkout = CheckoutKind.SelfService, ItemsPerMinute = 0.02f, PaymentMinutes = 30f });
        r.AddEquipment(new EquipmentDef { Id = "staffed_till", DisplayName = "Staffed till", Category = BuildCategory.Checkout, WidthCells = 4, DepthCells = 4, ClearanceCells = 4, BackClearanceCells = 4, Checkout = CheckoutKind.Staffed, ItemsPerMinute = 5f, PaymentMinutes = 0.5f });
        r.AddEquipment(new EquipmentDef { Id = "staff_table", DisplayName = "Staff table", Category = BuildCategory.StaffFacilities, WidthCells = 4, DepthCells = 4, StaffRest = true });
        var bed = new[] { new ShelfLevelDef(0.8f, 0.58f, 0.1f, 0.4f) };
        r.AddEquipment(new EquipmentDef { Id = "meat_counter", DisplayName = "Meat counter", Category = BuildCategory.Refrigeration, WidthCells = 8, DepthCells = 4, ClearanceCells = 4, BackClearanceCells = 4, Temperature = TemperatureClass.Chilled, Shelves = bed, ShelfWidthM = 1.9f, ServedBy = "Butcher" });
        r.AddEquipment(new EquipmentDef { Id = "oven", DisplayName = "Oven", Category = BuildCategory.Shelving, WidthCells = 4, DepthCells = 4, ClearanceCells = 4, ServedBy = "Baker" });
        r.Products.AddDepartmentJson(ProductsJson, "test.json");
        r.Products.AddDepartmentJson(AlcoholJson, "alcohol.json");
        r.Products.AddDepartmentJson(BakeryJson, "bakery.json");
        r.Products.AddDepartmentJson(DairyJson, "dairy.json");
        r.AddOpening(new OpeningDef { Id = "door", DisplayName = "Door", Kind = OpeningKind.Door, SpanTiles = 1 });
        r.AddOpening(new OpeningDef { Id = "double_door", DisplayName = "Double door", Kind = OpeningKind.Door, SpanTiles = 2 });
        return r;
    }

    public static Simulation Sim(int width = 20, int depth = 20) =>
        new(Registry(), new GameSettings { PlotWidthTiles = width, PlotDepthTiles = depth, StartingMoneyPence = 75_000_00, FreeConstruction = true, InstantDeliveries = true, Shoplifting = false, Breakdowns = false });

    private const string ProductsJson = """
        { "department": "grocery", "name": "Grocery", "order": 1, "storage": "Ambient", "subgroups": ["Beans", "Cola"],
          "products": [
            { "id": "beans", "name": "Beans", "brand": "Testco", "tier": "standard", "subgroup": "Beans", "package": "tin", "size": "400 g",
              "dims": [75, 110, 75], "stack": 3, "case": 12, "cost": 40, "rrp": 80, "life": 700, "demand": 1.5, "quality": 0.6 },
            { "id": "cola_can", "line": "cola", "name": "Cola", "brand": "Fizz", "tier": "branded", "subgroup": "Cola", "package": "can", "size": "330 ml",
              "dims": [66, 115, 66], "stack": 2, "case": 24, "cost": 50, "rrp": 90, "life": 270, "demand": 1.8, "quality": 0.7 },
            { "id": "cola_big", "line": "cola", "name": "Cola", "brand": "Fizz", "tier": "branded", "subgroup": "Cola", "package": "bottle", "size": "2 L",
              "dims": [105, 330, 105], "stack": 1, "case": 6, "cost": 120, "rrp": 200, "life": 180, "demand": 1.0, "quality": 0.7 }
          ] }
        """;

    private const string AlcoholJson = """
        { "department": "alcohol", "name": "Alcohol", "order": 3, "storage": "Ambient", "subgroups": ["Lager"],
          "products": [
            { "id": "lager", "name": "Lager", "brand": "Hop", "tier": "branded", "subgroup": "Lager", "package": "can", "size": "440 ml",
              "dims": [66, 160, 66], "stack": 1, "case": 24, "cost": 70, "rrp": 120, "life": 300, "demand": 3.0, "quality": 0.7 }
          ] }
        """;

    private const string BakeryJson = """
        { "department": "biscuits_bakery", "name": "Bakery", "order": 4, "storage": "Ambient", "subgroups": ["Rolls"],
          "products": [
            { "id": "rolls", "name": "Rolls", "brand": "Oven", "tier": "standard", "subgroup": "Rolls", "package": "bag", "size": "6 pack",
              "dims": [200, 90, 150], "stack": 1, "case": 8, "cost": 60, "rrp": 110, "life": 3, "demand": 2.0, "quality": 0.7 }
          ] }
        """;

    private const string DairyJson = """
        { "department": "dairy", "name": "Dairy", "order": 2, "storage": "Chilled", "subgroups": ["Milk"],
          "products": [
            { "id": "milk", "name": "Milk", "brand": "Dale", "tier": "standard", "subgroup": "Milk", "package": "bottle", "size": "2 pints",
              "dims": [105, 250, 105], "stack": 1, "case": 6, "cost": 80, "rrp": 125, "life": 8, "demand": 2.0, "quality": 0.6 }
          ] }
        """;

    public const int Chiller = 3;
    public const int Gondola = 4;
    public const int Racking = 5;
    public const int ColdStore = 6;
    public const int Till = 7;
    public const int SlowTill = 8;
    public const int StaffedTill = 9;
    public const int StaffTable = 10;
    public const int MeatCounter = 11;
    public const int Oven = 12;

    public const int Shelf = 0;
    public const int Crate = 1;
    public const int Island = 2;
    public const int Door = 0;
    public const int DoubleDoor = 1;
}
