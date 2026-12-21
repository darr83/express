using Godot;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Assets;

/// <summary>
/// Data file describing one piece of placeable equipment. One .tres per item in res://Data/Equipment.
/// Adding a file there adds the item to the game and to the build menu: no code changes are needed.
/// </summary>
[GlobalClass]
public partial class EquipmentDefinition : Resource
{
    /// <summary>Stable id used in save files. Never change it once released.</summary>
    [Export] public string Id { get; set; } = "";

    [Export] public string DisplayName { get; set; } = "";

    [Export] public BuildCategory Category { get; set; } = BuildCategory.Shelving;

    /// <summary>Position within its category in the build menu (lower first).</summary>
    [Export] public int SortOrder { get; set; }

    /// <summary>Wrapper scene for the model, from res://Scenes/Fixtures.</summary>
    [Export] public PackedScene? Scene { get; set; }

    /// <summary>Width (X) and depth (Z) in 0.25 m cells, with the front facing +Z.</summary>
    [Export] public Vector2I FootprintCells { get; set; } = new(4, 4);

    [Export] public float HeightM { get; set; } = 1.0f;

    /// <summary>Depth in cells of the access zone kept clear in front.</summary>
    [Export] public int ClearanceCells { get; set; }

    /// <summary>Depth in cells of the access zone kept clear behind, for double-sided equipment.</summary>
    [Export] public int BackClearanceCells { get; set; }

    [Export] public bool RequiresFloor { get; set; } = true;

    [Export] public TemperatureClass Temperature { get; set; } = TemperatureClass.Ambient;

    /// <summary>Purchase price in pence.</summary>
    [Export] public long CostPence { get; set; }

    [ExportGroup("Shelves")]

    /// <summary>Height of each shelf surface above the floor, bottom first. Empty for equipment that holds no products.</summary>
    [Export] public float[] ShelfHeightsM { get; set; } = System.Array.Empty<float>();

    /// <summary>Usable depth of each shelf. One value applies to every shelf.</summary>
    [Export] public float[] ShelfDepthsM { get; set; } = System.Array.Empty<float>();

    /// <summary>Distance from the front of the footprint to the front of each shelf. One value applies to every shelf.</summary>
    [Export] public float[] ShelfFrontOffsetsM { get; set; } = System.Array.Empty<float>();

    /// <summary>Height products on the top shelf may reach.</summary>
    [Export] public float ShelfTopM { get; set; }

    /// <summary>Room above each shelf when it is not limited by the shelf above (stepped displays). 0 = work it out.</summary>
    [Export] public float ShelfClearHeightM { get; set; }

    [Export] public float ShelfWidthM { get; set; }

    /// <summary>The same shelves are repeated on the back.</summary>
    [Export] public bool DoubleSided { get; set; }

    /// <summary>Department ids this equipment is limited to. Empty = anything of the right temperature.</summary>
    [Export] public string[] AllowedDepartments { get; set; } = System.Array.Empty<string>();

    /// <summary>Above 1 for promotional stands and aisle ends: products here are picked up more often.</summary>
    [Export] public float MerchandisingBonus { get; set; } = 1f;

    [ExportGroup("Checkout")]

    [Export] public CheckoutKind Checkout { get; set; } = CheckoutKind.None;

    /// <summary>Items scanned per game minute.</summary>
    [Export] public float ItemsPerMinute { get; set; }

    /// <summary>Game minutes to pay and pack.</summary>
    [Export] public float PaymentMinutes { get; set; }

    /// <summary>Staff can take their break here.</summary>
    [Export] public bool StaffRest { get; set; }

    /// <summary>The job that works here: Butcher, Fishmonger, DeliAssistant or Baker. Empty for none.</summary>
    [Export] public string ServedBy { get; set; } = "";

    /// <summary>True for the goods-in point, where deliveries are left.</summary>
    [Export] public bool DeliveryPoint { get; set; }

    [ExportGroup("Storage")]

    /// <summary>Wholesale cases of back stock this equipment stores.</summary>
    [Export] public int StorageCases { get; set; }

    private ShelfLevelDef[] BuildShelves()
    {
        var levels = new ShelfLevelDef[ShelfHeightsM.Length];
        for (int i = 0; i < levels.Length; i++)
        {
            float clear = ShelfClearHeightM > 0f
                ? ShelfClearHeightM
                : (i + 1 < levels.Length ? ShelfHeightsM[i + 1] - 0.05f : ShelfTopM) - ShelfHeightsM[i];
            if (clear <= 0f || ShelfDepthsM.Length == 0 || ShelfFrontOffsetsM.Length == 0 || ShelfWidthM <= 0f)
                throw new System.InvalidOperationException($"Equipment '{Id}' has incomplete shelf data.");
            levels[i] = new ShelfLevelDef(ShelfHeightsM[i], Pick(ShelfDepthsM, i), Pick(ShelfFrontOffsetsM, i), clear);
        }

        return levels;
    }

    private static float Pick(float[] values, int i) => values[System.Math.Min(i, values.Length - 1)];

    /// <summary>Converts to the engine-independent form used by the simulation.</summary>
    public EquipmentDef ToCore() => new()
    {
        Id = Id,
        DisplayName = DisplayName,
        Category = Category,
        WidthCells = FootprintCells.X,
        DepthCells = FootprintCells.Y,
        HeightM = HeightM,
        ClearanceCells = ClearanceCells,
        BackClearanceCells = BackClearanceCells,
        RequiresFloor = RequiresFloor,
        Temperature = Temperature,
        CostPence = CostPence,
        Shelves = BuildShelves(),
        ShelfWidthM = ShelfWidthM,
        DoubleSided = DoubleSided,
        AllowedDepartments = AllowedDepartments,
        StorageCases = StorageCases,
        Checkout = Checkout,
        ItemsPerMinute = ItemsPerMinute,
        PaymentMinutes = PaymentMinutes,
        MerchandisingBonus = MerchandisingBonus,
        StaffRest = StaffRest,
        DeliveryPoint = DeliveryPoint,
        ServedBy = ServedBy,
    };
}
