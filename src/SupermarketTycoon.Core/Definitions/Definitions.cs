using System;
using System.Collections.Generic;

namespace SupermarketTycoon.Core.Definitions;

/// <summary>The twelve construction categories from the game specification.</summary>
public enum BuildCategory
{
    WallsAndStructures,
    Floors,
    DoorsAndWindows,
    Shelving,
    Refrigeration,
    Checkout,
    DepartmentEquipment,
    WarehouseEquipment,
    StaffFacilities,
    CustomerFacilities,
    Decorations,
    External,
}

public enum CheckoutKind
{
    None,

    /// <summary>A till worked by a cashier.</summary>
    Staffed,

    /// <summary>Customers scan their own shopping.</summary>
    SelfService,
}

public enum TemperatureClass
{
    Ambient,
    Chilled,
    Frozen,
}

/// <summary>
/// Static description of a placeable piece of equipment (shelf, chiller, till...).
/// Sizes are in fine cells (0.25 m) at rotation R0, where the front faces +Z.
/// </summary>
public sealed record EquipmentDef
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required BuildCategory Category { get; init; }

    /// <summary>Footprint width along X at R0, in cells.</summary>
    public required int WidthCells { get; init; }

    /// <summary>Footprint depth along Z at R0, in cells.</summary>
    public required int DepthCells { get; init; }

    /// <summary>Height in metres. Used for picking and later for sight lines.</summary>
    public float HeightM { get; init; } = 1.0f;

    /// <summary>
    /// Depth, in cells, of the access zone in front of the object. Nothing solid may be built there,
    /// which guarantees customers and staff can reach the equipment.
    /// </summary>
    public int ClearanceCells { get; init; }

    /// <summary>
    /// Depth, in cells, of a second access zone behind the object, for equipment that is used from both
    /// sides (double-sided gondolas, island freezers, staffed counters).
    /// </summary>
    public int BackClearanceCells { get; init; }

    /// <summary>True if the object can only stand on a constructed floor.</summary>
    public bool RequiresFloor { get; init; } = true;

    public TemperatureClass Temperature { get; init; } = TemperatureClass.Ambient;

    /// <summary>Purchase price in pence. Recorded now; charged once the finance system exists.</summary>
    public long CostPence { get; init; }

    /// <summary>The shelves products can be put on, from the bottom up. Empty for equipment that holds no products.</summary>
    public IReadOnlyList<ShelfLevelDef> Shelves { get; init; } = Array.Empty<ShelfLevelDef>();

    /// <summary>Usable width of each shelf in metres.</summary>
    public float ShelfWidthM { get; init; }

    /// <summary>True if the same shelves are repeated on the back, shopped from behind.</summary>
    public bool DoubleSided { get; init; }

    /// <summary>Department ids this equipment may hold. Empty means anything of the right temperature.</summary>
    public IReadOnlyList<string> AllowedDepartments { get; init; } = Array.Empty<string>();

    /// <summary>Wholesale cases of back stock this equipment can store (warehouse racking, cold stores).</summary>
    public int StorageCases { get; init; }

    /// <summary>What kind of checkout this is, if any.</summary>
    public CheckoutKind Checkout { get; init; } = CheckoutKind.None;

    /// <summary>Items scanned per game minute at this checkout.</summary>
    public float ItemsPerMinute { get; init; }

    /// <summary>Game minutes taken to pay and pack, on top of scanning.</summary>
    public float PaymentMinutes { get; init; }

    /// <summary>
    /// How much more likely products here are to be picked up: above 1 for promotional stands and aisle ends.
    /// </summary>
    public float MerchandisingBonus { get; init; } = 1f;

    /// <summary>True for somewhere staff can sit down on their break.</summary>
    public bool StaffRest { get; init; }

    /// <summary>
    /// The job that works at this equipment ("Butcher", "Fishmonger", "DeliAssistant", "Baker"), or empty.
    /// A serve-over counter only sells while its member of staff is behind it.
    /// </summary>
    public string ServedBy { get; init; } = "";

    /// <summary>True for the goods-in point: deliveries are left beside it.</summary>
    public bool DeliveryPoint { get; init; }

    public bool IsStockable => Shelves.Count > 0;

    /// <summary>Number of separately planned shelves: levels, doubled for double-sided units.</summary>
    public int ShelfCount => Shelves.Count * (DoubleSided ? 2 : 1);
}

/// <summary>One shelf of a piece of equipment, in metres, measured on the model.</summary>
/// <param name="HeightM">Height of the shelf surface above the floor.</param>
/// <param name="DepthM">Usable depth, front to back.</param>
/// <param name="FrontOffsetM">Distance from the front edge of the footprint to the front of the shelf.</param>
/// <param name="ClearHeightM">Room above the shelf surface for products.</param>
public sealed record ShelfLevelDef(float HeightM, float DepthM, float FrontOffsetM, float ClearHeightM);

public enum OpeningKind
{
    Door,
    Window,
}

/// <summary>Static description of something that is built into a wall and replaces wall segments.</summary>
public sealed record OpeningDef
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required OpeningKind Kind { get; init; }

    /// <summary>How many 1 m wall segments the opening replaces.</summary>
    public required int SpanTiles { get; init; }

    /// <summary>
    /// Depth, in cells, kept free on both sides so people can walk through. Zero for windows.
    /// </summary>
    public int ClearanceCells { get; init; } = 4;

    public long CostPence { get; init; }
}

public sealed record FloorMaterialDef
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }

    /// <summary>Base colour as "#RRGGBB".</summary>
    public required string Color { get; init; }

    /// <summary>
    /// True for surfaces that belong outside (paving, tarmac). Walls treat them as open ground: a wall
    /// between a room and a pavement is an outside wall.
    /// </summary>
    public bool Outdoor { get; init; }

    public long CostPencePerTile { get; init; }
}

public sealed record WallMaterialDef
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }

    /// <summary>Base colour as "#RRGGBB".</summary>
    public required string Color { get; init; }

    public long CostPencePerSegment { get; init; }
}

/// <summary>
/// A list of definitions of one kind with fast lookup by string id (stable, used in save files)
/// and by dense runtime index (used in hot arrays). Index 0 is the first definition; callers that
/// need a "none" value store index + 1.
/// </summary>
public sealed class DefTable<T> where T : class
{
    private readonly List<T> _items = new();
    private readonly Dictionary<string, int> _indexById = new(StringComparer.Ordinal);
    private readonly Func<T, string> _idOf;

    public DefTable(Func<T, string> idOf) => _idOf = idOf;

    public int Count => _items.Count;
    public IReadOnlyList<T> All => _items;
    public T this[int index] => _items[index];

    public int Add(T def)
    {
        string id = _idOf(def);
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Definition id must not be empty.");
        if (_indexById.ContainsKey(id)) throw new ArgumentException($"Duplicate definition id '{id}'.");
        _items.Add(def);
        _indexById[id] = _items.Count - 1;
        return _items.Count - 1;
    }

    public bool TryGetIndex(string id, out int index) => _indexById.TryGetValue(id, out index);

    public int IndexOf(string id) =>
        _indexById.TryGetValue(id, out int i) ? i : throw new KeyNotFoundException($"Unknown definition id '{id}'.");

    public T Get(string id) => _items[IndexOf(id)];

    public T? Find(string id) => _indexById.TryGetValue(id, out int i) ? _items[i] : null;
}

/// <summary>All static content definitions. Built once at start-up and treated as read-only afterwards.</summary>
public sealed class DefinitionRegistry
{
    public DefTable<EquipmentDef> Equipment { get; } = new(d => d.Id);
    public DefTable<OpeningDef> Openings { get; } = new(d => d.Id);
    public DefTable<FloorMaterialDef> FloorMaterials { get; } = new(d => d.Id);
    public DefTable<WallMaterialDef> WallMaterials { get; } = new(d => d.Id);

    /// <summary>Every product that can be stocked.</summary>
    public Products.ProductCatalog Products { get; } = new();

    public void AddEquipment(EquipmentDef def)
    {
        if (def.WidthCells <= 0 || def.DepthCells <= 0)
            throw new ArgumentException($"Equipment '{def.Id}' must have a positive footprint.");
        if (def.ClearanceCells < 0 || def.BackClearanceCells < 0)
            throw new ArgumentException($"Equipment '{def.Id}' has negative clearance.");
        Equipment.Add(def);
    }

    public void AddOpening(OpeningDef def)
    {
        if (def.SpanTiles <= 0) throw new ArgumentException($"Opening '{def.Id}' must span at least one wall segment.");
        Openings.Add(def);
    }
}
