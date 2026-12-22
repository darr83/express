using System;
using System.Collections.Generic;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Products;
using SupermarketTycoon.Core.Time;

namespace SupermarketTycoon.Core.Stock;

public enum StockError
{
    None = 0,
    NotStockable,
    NoSuchShelf,
    WrongTemperature,
    WrongDepartment,
    TooTall,
    TooDeep,
    ShelfFull,
    AlreadyOnShelf,
    NotOnShelf,
    NotEnoughMoney,
    NoStorage,
    WarehouseFull,
    NothingToDo,
}

public readonly record struct StockResult(StockError Error)
{
    public static readonly StockResult Success = new(StockError.None);
    public bool Ok => Error == StockError.None;

    public static implicit operator StockResult(StockError error) => new(error);

    public string Message => Error switch
    {
        StockError.None => "",
        StockError.NotStockable => "This equipment does not hold products",
        StockError.NoSuchShelf => "There is no such shelf",
        StockError.WrongTemperature => "This product needs different refrigeration",
        StockError.WrongDepartment => "This display is not meant for that kind of product",
        StockError.TooTall => "The product is too tall for this shelf",
        StockError.TooDeep => "The product is too deep for this shelf",
        StockError.ShelfFull => "There is not enough room left on the shelf",
        StockError.AlreadyOnShelf => "That product is already on this shelf",
        StockError.NotOnShelf => "That product is not on this shelf",
        StockError.NotEnoughMoney => "Not enough money",
        StockError.NoStorage => "There is nowhere to store this: build suitable warehouse storage first",
        StockError.WarehouseFull => "The warehouse storage for this kind of product is full",
        StockError.NothingToDo => "Nothing to change",
        _ => Error.ToString(),
    };
}

/// <summary>A special offer on a product.</summary>
public enum Promotion
{
    None,

    /// <summary>10% off.</summary>
    TenOff,

    /// <summary>25% off.</summary>
    QuarterOff,

    /// <summary>Half price, to clear stock.</summary>
    Clearance,

    /// <summary>Three for the price of two.</summary>
    ThreeForTwo,

    /// <summary>Buy one, get one free.</summary>
    BuyOneGetOneFree,

    /// <summary>10% off for loyalty card holders only.</summary>
    LoyaltyPrice,
}

public static class PromotionInfo
{
    public static string Name(Promotion p) => p switch
    {
        Promotion.TenOff => "10% off",
        Promotion.QuarterOff => "25% off",
        Promotion.Clearance => "Half price clearance",
        Promotion.ThreeForTwo => "3 for 2",
        Promotion.BuyOneGetOneFree => "Buy one get one free",
        Promotion.LoyaltyPrice => "Loyalty card price (10% off)",
        _ => "No offer",
    };

    /// <summary>The fraction taken off the price of each unit paid for.</summary>
    public static double Discount(Promotion p, bool hasCard) => p switch
    {
        Promotion.TenOff => 0.10,
        Promotion.QuarterOff => 0.25,
        Promotion.Clearance => 0.50,
        Promotion.LoyaltyPrice => hasCard ? 0.10 : 0.0,
        _ => 0.0,
    };

    /// <summary>How much more an offer catches the eye than the same product at full price.</summary>
    public static double Pull(Promotion p, bool hasCard) => p switch
    {
        Promotion.TenOff => 1.3,
        Promotion.QuarterOff => 1.8,
        Promotion.Clearance => 2.6,
        Promotion.ThreeForTwo => 1.6,
        Promotion.BuyOneGetOneFree => 2.2,
        Promotion.LoyaltyPrice => hasCard ? 1.3 : 1.0,
        _ => 1.0,
    };
}

/// <summary>One product's space on a shelf: how many packs wide, and what is there now.</summary>
public sealed class ShelfFacing
{
    public required int Product { get; init; }

    /// <summary>Packs side by side at the front of the shelf.</summary>
    public int Facings { get; set; }

    /// <summary>How many units fit, worked out from the pack and shelf sizes.</summary>
    public int Capacity { get; set; }

    public LotList Stock { get; } = new();
}

/// <summary>The planned layout and current stock of one piece of equipment.</summary>
public sealed class FixtureStock
{
    public FixtureStock(int objectId, int shelfCount)
    {
        ObjectId = objectId;
        Shelves = new List<ShelfFacing>[shelfCount];
        for (int i = 0; i < shelfCount; i++) Shelves[i] = new List<ShelfFacing>();
    }

    public int ObjectId { get; }

    /// <summary>Shelf index = level for the front; levels + level for the back of a double-sided unit.</summary>
    public List<ShelfFacing>[] Shelves { get; }

    public bool IsEmptyPlan
    {
        get
        {
            foreach (List<ShelfFacing> shelf in Shelves)
                if (shelf.Count > 0) return false;
            return true;
        }
    }
}

/// <summary>
/// All stock in the store: what is on each shelf, what is in the warehouse, and what each product sells
/// for. It is the only thing allowed to move stock, so every unit is always accounted for.
/// </summary>
public sealed class StoreStock
{
    /// <summary>Gap left between neighbouring facings, in millimetres.</summary>
    private const int FacingGapMm = 4;

    private readonly BuildingModel _building;
    private readonly ProductCatalog _catalog;
    private readonly GameClock _clock;
    private readonly Finance _finance;
    private readonly Dictionary<int, FixtureStock> _fixtures = new();
    private readonly Dictionary<int, FixtureStock> _removed = new();   // plans of deleted equipment, kept for undo
    private readonly LotList[] _warehouse;
    private readonly long[] _retailPrice;
    private readonly int[] _shelfUnits;       // per product: units on all shelves
    private readonly int[] _shelfCapacity;    // per product: capacity of all its facings
    private readonly long[] _costPrice;       // per product: current wholesale cost
    private readonly Promotion[] _promotion;  // per product: the offer on it
    private readonly int[,] _sold;            // per product: units sold on each of the last SalesDays days (ring, by day number)
    private readonly long[] _soldEver;        // per product: units sold since the game began
    private readonly int[] _onOrder;          // per product: units paid for and not yet delivered
    private readonly LotList[] _goodsIn;      // per product: delivered, waiting at the delivery point to be put away

    public StoreStock(BuildingModel building, ProductCatalog catalog, GameClock clock, Finance finance)
    {
        _building = building;
        _catalog = catalog;
        _clock = clock;
        _finance = finance;
        _warehouse = new LotList[catalog.Count];
        _retailPrice = new long[catalog.Count];
        _shelfUnits = new int[catalog.Count];
        _shelfCapacity = new int[catalog.Count];
        _costPrice = new long[catalog.Count];
        _promotion = new Promotion[catalog.Count];
        _sold = new int[catalog.Count, SalesDays];
        _soldEver = new long[catalog.Count];
        _onOrder = new int[catalog.Count];
        _goodsIn = new LotList[catalog.Count];
        for (int i = 0; i < catalog.Count; i++)
        {
            _warehouse[i] = new LotList();
            _goodsIn[i] = new LotList();
            _retailPrice[i] = catalog[i].RrpPence;
            _costPrice[i] = catalog[i].BaseCostPence;
        }

        building.ObjectRemoved += OnObjectRemoved;
        building.ObjectAdded += OnObjectAdded;
    }

    public ProductCatalog Catalog => _catalog;
    public IReadOnlyDictionary<int, FixtureStock> Fixtures => _fixtures;

    /// <summary>Units thrown away because they expired, since the game began.</summary>
    public long WastedUnits { get; private set; }

    /// <summary>The layout or stock of a fixture changed.</summary>
    public event Action<int>? FixtureChanged;

    public event Action? WarehouseChanged;
    public event Action<int>? PriceChanged;

    // ---- prices ----

    public long RetailPrice(int product) => _retailPrice[product];

    /// <summary>What one unit costs from the wholesaler today.</summary>
    public long CostPrice(int product) => _costPrice[product];

    /// <summary>Set by the market simulation when wholesale prices move.</summary>
    public void SetCostPrice(int product, long pence) => _costPrice[product] = Math.Max(1, pence);

    public void SetRetailPrice(int product, long pence)
    {
        pence = Math.Clamp(pence, 1, 999_999);
        if (_retailPrice[product] == pence) return;
        _retailPrice[product] = pence;
        PriceChanged?.Invoke(product);
    }

    // ---- offers and sales history ----

    /// <summary>Days of unit sales kept for each product.</summary>
    public const int SalesDays = 7;

    public Promotion PromotionOn(int product) => _promotion[product];

    public void SetPromotion(int product, Promotion promotion)
    {
        if (_promotion[product] == promotion) return;
        _promotion[product] = promotion;
        PriceChanged?.Invoke(product);
    }

    public int PromotionCount
    {
        get
        {
            int n = 0;
            foreach (Promotion p in _promotion)
                if (p != Promotion.None) n++;
            return n;
        }
    }

    /// <summary>What one unit costs a customer today, offers included.</summary>
    public long SellingPrice(int product, bool hasCard = false)
    {
        double discount = PromotionInfo.Discount(_promotion[product], hasCard);
        return discount <= 0 ? _retailPrice[product] : Math.Max(1, (long)Math.Round(_retailPrice[product] * (1.0 - discount)));
    }

    /// <summary>Records units going through the till.</summary>
    public void RecordSale(int product, int units)
    {
        _sold[product, _clock.Day % SalesDays] += units;
        _soldEver[product] += units;
    }

    public int SoldToday(int product) => _sold[product, _clock.Day % SalesDays];

    /// <summary>Units sold over the last seven days, today included.</summary>
    public int SoldThisWeek(int product)
    {
        int n = 0;
        for (int d = 0; d < SalesDays; d++) n += _sold[product, d];
        return n;
    }

    public long SoldEver(int product) => _soldEver[product];

    /// <summary>Midnight: the slot for the new day is cleared.</summary>
    internal void StartSalesDay(int day)
    {
        for (int i = 0; i < _promotion.Length; i++) _sold[i, day % SalesDays] = 0;
    }

    internal void RestoreSales(int product, int[] week, long ever)
    {
        for (int d = 0; d < SalesDays && d < week.Length; d++) _sold[product, d] = week[d];
        _soldEver[product] = ever;
    }

    internal int[] SalesWeek(int product)
    {
        var week = new int[SalesDays];
        for (int d = 0; d < SalesDays; d++) week[d] = _sold[product, d];
        return week;
    }

    /// <summary>Throws away everything on one unit (a chiller that has been off too long). Returns the units lost.</summary>
    public int SpoilFixture(int objectId)
    {
        if (!_fixtures.TryGetValue(objectId, out FixtureStock? fixture)) return 0;
        int lost = 0;
        long value = 0;
        foreach (List<ShelfFacing> shelf in fixture.Shelves)
            foreach (ShelfFacing f in shelf)
            {
                int n = f.Stock.Total;
                if (n == 0) continue;
                f.Stock.Clear();
                _shelfUnits[f.Product] -= n;
                lost += n;
                value += n * _costPrice[f.Product];
            }

        if (lost == 0) return 0;
        WastedUnits += lost;
        _finance.RecordWaste(value);
        FixtureChanged?.Invoke(objectId);
        return lost;
    }

    /// <summary>Profit as a fraction of the selling price.</summary>
    public double Margin(int product) => 1.0 - (double)_costPrice[product] / _retailPrice[product];

    // ---- queries ----

    public int WarehouseUnits(int product) => _warehouse[product].Total;
    public LotList WarehouseLots(int product) => _warehouse[product];
    public int ShelfUnits(int product) => _shelfUnits[product];
    public int ShelfCapacity(int product) => _shelfCapacity[product];

    /// <summary>True if the product has a place on at least one shelf.</summary>
    public bool IsRanged(int product) => _shelfCapacity[product] > 0;

    public FixtureStock? FixtureOf(int objectId) => _fixtures.TryGetValue(objectId, out FixtureStock? f) ? f : null;

    /// <summary>The shelf definition and whether it is on the back of the unit.</summary>
    public static (ShelfLevelDef Level, bool Back) ShelfOf(EquipmentDef def, int shelf)
    {
        int levels = def.Shelves.Count;
        return (def.Shelves[shelf % levels], shelf >= levels);
    }

    /// <summary>How many units of a product one facing holds on a shelf, or an error if it does not fit at all.</summary>
    public static (int Units, StockError Error) UnitsPerFacing(ShelfLevelDef level, ProductDef product)
    {
        if (product.HeightMm > level.ClearHeightM * 1000f) return (0, StockError.TooTall);
        int rows = (int)(level.DepthM * 1000f / product.DepthMm);
        if (rows < 1) return (0, StockError.TooDeep);
        int stack = Math.Min(product.MaxStack, (int)(level.ClearHeightM * 1000f / product.HeightMm));
        return (rows * Math.Max(1, stack), StockError.None);
    }

    /// <summary>Millimetres of shelf width in use.</summary>
    public int UsedWidthMm(FixtureStock fixture, int shelf)
    {
        int used = 0;
        foreach (ShelfFacing f in fixture.Shelves[shelf]) used += f.Facings * (_catalog[f.Product].WidthMm + FacingGapMm);
        return used;
    }

    /// <summary>How many more facings of a product would fit on a shelf.</summary>
    public int FreeFacings(int objectId, int shelf, int product)
    {
        if (!TryGetStockable(objectId, out EquipmentDef? def) || shelf < 0 || shelf >= def.ShelfCount) return 0;
        int used = _fixtures.TryGetValue(objectId, out FixtureStock? fixture) ? UsedWidthMm(fixture, shelf) : 0;
        return Math.Max(0, ((int)(def.ShelfWidthM * 1000f) - used) / (_catalog[product].WidthMm + FacingGapMm));
    }

    /// <summary>
    /// True if the equipment keeps the product at a safe temperature. Chilled and frozen food need the
    /// matching equipment; ambient products may also be sold cold from a chiller (drinks, for example).
    /// </summary>
    public static bool TemperatureSuits(ProductDef product, EquipmentDef equipment) =>
        product.Storage == equipment.Temperature ||
        (product.Storage == TemperatureClass.Ambient && equipment.Temperature == TemperatureClass.Chilled);

    public StockResult CanAllocate(int objectId, int shelf, int product, int facings)
    {
        if (!TryGetStockable(objectId, out EquipmentDef? def)) return StockError.NotStockable;
        if (shelf < 0 || shelf >= def.ShelfCount) return StockError.NoSuchShelf;
        ProductDef p = _catalog[product];
        if (!TemperatureSuits(p, def)) return StockError.WrongTemperature;
        if (def.AllowedDepartments.Count > 0 && !Contains(def.AllowedDepartments, _catalog.Departments[p.Department].Id)) return StockError.WrongDepartment;
        (int _, StockError fit) = UnitsPerFacing(ShelfOf(def, shelf).Level, p);
        if (fit != StockError.None) return fit;
        if (facings < 1 || FreeFacings(objectId, shelf, product) < facings) return StockError.ShelfFull;
        return StockResult.Success;
    }

    // ---- planning shelves ----

    /// <summary>Gives a product some facings on a shelf, or adds facings if it is already there.</summary>
    public StockResult Allocate(int objectId, int shelf, int product, int facings = 1)
    {
        StockResult check = CanAllocate(objectId, shelf, product, facings);
        if (!check.Ok) return check;
        EquipmentDef def = _building.DefOf(_building.Objects[objectId]);
        if (!_fixtures.TryGetValue(objectId, out FixtureStock? fixture)) _fixtures[objectId] = fixture = new FixtureStock(objectId, def.ShelfCount);

        ShelfFacing? facing = fixture.Shelves[shelf].Find(f => f.Product == product);
        if (facing is null)
        {
            facing = new ShelfFacing { Product = product };
            fixture.Shelves[shelf].Add(facing);
        }

        int perFacing = UnitsPerFacing(ShelfOf(def, shelf).Level, _catalog[product]).Units;
        facing.Facings += facings;
        _shelfCapacity[product] += facings * perFacing;
        facing.Capacity = facing.Facings * perFacing;
        FixtureChanged?.Invoke(objectId);
        return StockResult.Success;
    }

    /// <summary>Takes facings away from a product; at zero it leaves the shelf. Stock that no longer fits goes back to the warehouse.</summary>
    public StockResult RemoveFacings(int objectId, int shelf, int product, int facings = int.MaxValue)
    {
        if (!_fixtures.TryGetValue(objectId, out FixtureStock? fixture) || shelf < 0 || shelf >= fixture.Shelves.Length) return StockError.NoSuchShelf;
        ShelfFacing? facing = fixture.Shelves[shelf].Find(f => f.Product == product);
        if (facing is null) return StockError.NotOnShelf;

        int perFacing = facing.Capacity / facing.Facings;
        int removed = Math.Min(facings, facing.Facings);
        facing.Facings -= removed;
        facing.Capacity = facing.Facings * perFacing;
        _shelfCapacity[product] -= removed * perFacing;
        int surplus = facing.Stock.Total - facing.Capacity;
        if (surplus > 0)
        {
            facing.Stock.MoveTo(_warehouse[product], surplus);   // newest would be ideal; oldest-first keeps the code simple
            _shelfUnits[product] -= surplus;
            WarehouseChanged?.Invoke();
        }

        if (facing.Facings == 0) fixture.Shelves[shelf].Remove(facing);
        FixtureChanged?.Invoke(objectId);
        return StockResult.Success;
    }

    /// <summary>Clears every shelf of a fixture, sending its stock back to the warehouse.</summary>
    public void ClearFixture(int objectId)
    {
        if (!_fixtures.TryGetValue(objectId, out FixtureStock? fixture)) return;
        for (int shelf = 0; shelf < fixture.Shelves.Length; shelf++)
            foreach (ShelfFacing f in fixture.Shelves[shelf].ToArray())
                RemoveFacings(objectId, shelf, f.Product);
    }

    /// <summary>
    /// Plans every empty shelf of a fixture with the best-selling products of a department (or one
    /// subgroup) that fit, a different product on each stretch of shelf. Returns how many products were placed.
    /// </summary>
    public int AutoFill(int objectId, int department, int subgroup = -1)
    {
        if (!TryGetStockable(objectId, out EquipmentDef? def)) return 0;
        var candidates = new List<ProductDef>();
        foreach (int index in _catalog.Departments[department].Products)
        {
            ProductDef p = _catalog[index];
            if (subgroup >= 0 && p.Subgroup != subgroup) continue;
            if (TemperatureSuits(p, def)) candidates.Add(p);
        }

        // Products not yet on any shelf come first, then by demand.
        candidates.Sort((a, b) =>
        {
            int ranged = IsRanged(a.Index).CompareTo(IsRanged(b.Index));
            return ranged != 0 ? ranged : b.BaseDemand.CompareTo(a.BaseDemand);
        });

        int placed = 0, next = 0;
        for (int shelf = 0; shelf < def.ShelfCount && candidates.Count > 0; shelf++)
        {
            if (_fixtures.TryGetValue(objectId, out FixtureStock? existing) && existing.Shelves[shelf].Count > 0) continue;
            int attempts = 0;
            while (attempts < candidates.Count)
            {
                ProductDef p = candidates[next % candidates.Count];
                next++;
                attempts++;
                int free = FreeFacings(objectId, shelf, p.Index);
                if (free < 1) continue;
                // Aim for about a third of the shelf per product, at least two facings where they fit.
                int want = Math.Clamp((int)(def.ShelfWidthM * 1000f / 3f / p.WidthMm), 1, free);
                if (!Allocate(objectId, shelf, p.Index, want).Ok) continue;
                placed++;
                attempts = 0;
                if (FreeFacings(objectId, shelf, candidates[next % candidates.Count].Index) < 1 && SmallestFits(objectId, shelf, candidates) < 0) break;
            }
        }

        return placed;
    }

    private int SmallestFits(int objectId, int shelf, List<ProductDef> candidates)
    {
        for (int i = 0; i < candidates.Count; i++)
            if (CanAllocate(objectId, shelf, candidates[i].Index, 1).Ok) return i;
        return -1;
    }

    // ---- warehouse ----

    /// <summary>Cases of storage for a temperature class, from the warehouse equipment on the plot.</summary>
    public int StorageCapacityCases(TemperatureClass storage)
    {
        int cases = 0;
        foreach (PlacedObject o in _building.Objects.Values)
        {
            EquipmentDef def = _building.DefOf(o);
            if (def.StorageCases > 0 && def.Temperature == storage) cases += def.StorageCases;
        }

        return cases;
    }

    /// <summary>
    /// Cases of storage in use or spoken for (on order, or waiting at the delivery point). Part cases are packed together, so 6 loose units
    /// of one product and 6 of another (both in cases of 12) take one case of space between them.
    /// </summary>
    public int StorageUsedCases(TemperatureClass storage)
    {
        double cases = 0;
        for (int i = 0; i < _warehouse.Length; i++)
        {
            int units = _warehouse[i].Total + _onOrder[i] + _goodsIn[i].Total;
            if (units == 0 || _catalog[i].Storage != storage) continue;
            cases += (double)units / _catalog[i].CaseSize;
        }

        return (int)Math.Ceiling(cases - 1e-9);
    }

    public long OrderCost(int product, int cases) => _costPrice[product] * _catalog[product].CaseSize * cases;

    public StockResult CanReceive(int product, int cases)
    {
        TemperatureClass storage = _catalog[product].Storage;
        int capacity = StorageCapacityCases(storage);
        if (capacity == 0) return StockError.NoStorage;
        if (StorageUsedCases(storage) + cases > capacity) return StockError.WarehouseFull;
        return StockResult.Success;
    }

    /// <summary>
    /// Where a paid-for order goes: the market books it onto a supplier's delivery. Null means stock arrives
    /// in the warehouse at once (the sandbox option, and tests of the stock rules on their own).
    /// Arguments: product, cases, pence paid.
    /// </summary>
    public Action<int, int, long>? OrderRoute { get; set; }

    /// <summary>Buys whole cases at today's wholesale cost. They arrive with the supplier's next delivery.</summary>
    public StockResult OrderCases(int product, int cases)
    {
        if (cases <= 0) return StockError.NothingToDo;
        StockResult room = CanReceive(product, cases);
        if (!room.Ok) return room;
        long cost = OrderCost(product, cases);
        if (!_finance.TrySpend(LedgerCategory.StockPurchases, cost)) return StockError.NotEnoughMoney;
        int units = cases * _catalog[product].CaseSize;
        if (OrderRoute is null)
        {
            Receive(product, units, _clock.Day + _catalog[product].ShelfLifeDays);
        }
        else
        {
            _onOrder[product] += units;
            OrderRoute(product, cases, cost);
            WarehouseChanged?.Invoke();
        }

        return StockResult.Success;
    }

    /// <summary>Units paid for and not yet delivered.</summary>
    public int OnOrderUnits(int product) => _onOrder[product];

    /// <summary>Units delivered and waiting at the delivery point to be put away.</summary>
    public int GoodsInUnits(int product) => _goodsIn[product].Total;

    public int TotalGoodsInUnits
    {
        get
        {
            int n = 0;
            foreach (LotList l in _goodsIn) n += l.Total;
            return n;
        }
    }

    public int TotalOnOrderUnits
    {
        get
        {
            int n = 0;
            foreach (int u in _onOrder) n += u;
            return n;
        }
    }

    /// <summary>A delivery has been unloaded: ordered units become goods waiting at the delivery point.</summary>
    public void ArriveGoodsIn(int product, int units, int expiryDay)
    {
        _onOrder[product] = Math.Max(0, _onOrder[product] - units);
        _goodsIn[product].Add(units, expiryDay);
        WarehouseChanged?.Invoke();
    }

    /// <summary>Ordered units that will never come (a short delivery, a failed supplier).</summary>
    public void CancelOnOrder(int product, int units)
    {
        _onOrder[product] = Math.Max(0, _onOrder[product] - units);
        WarehouseChanged?.Invoke();
    }

    /// <summary>Picks up to <paramref name="maxUnits"/> of goods-in of one temperature class, oldest first, for putting away.</summary>
    public List<(int Product, LotList Lots)> TakeGoodsIn(int maxUnits, TemperatureClass? only = null)
    {
        var load = new List<(int, LotList)>();
        TemperatureClass? storage = only;
        for (int i = 0; i < _goodsIn.Length && maxUnits > 0; i++)
        {
            if (_goodsIn[i].Total == 0) continue;
            storage ??= _catalog[i].Storage;
            if (_catalog[i].Storage != storage) continue;
            var lots = new LotList();
            _goodsIn[i].MoveTo(lots, Math.Min(maxUnits, _goodsIn[i].Total));
            maxUnits -= lots.Total;
            load.Add((i, lots));
        }

        if (load.Count > 0) WarehouseChanged?.Invoke();
        return load;
    }

    /// <summary>The temperature class of the first goods waiting at the delivery point, chilled and frozen before ambient.</summary>
    public TemperatureClass? NextGoodsInClass()
    {
        TemperatureClass? found = null;
        for (int i = 0; i < _goodsIn.Length; i++)
        {
            if (_goodsIn[i].Total == 0) continue;
            TemperatureClass c = _catalog[i].Storage;
            if (c != TemperatureClass.Ambient) return c;
            found = c;
        }

        return found;
    }

    /// <summary>Puts carried lots into the warehouse.</summary>
    public void PutAway(int product, LotList lots)
    {
        foreach (StockLot lot in lots.Lots) _warehouse[product].Add(lot.Qty, lot.ExpiryDay);
        WarehouseChanged?.Invoke();
    }

    /// <summary>Hands carried lots back to the delivery point (a hauler who went off shift mid-trip).</summary>
    public void ReturnGoodsIn(int product, LotList lots)
    {
        foreach (StockLot lot in lots.Lots) _goodsIn[product].Add(lot.Qty, lot.ExpiryDay);
        WarehouseChanged?.Invoke();
    }

    public LotList GoodsInLots(int product) => _goodsIn[product];

    internal void RestoreOnOrder(int product, int units) => _onOrder[product] = units;

    /// <summary>Removes every unit of a product from the store (a recall). Returns the units taken.</summary>
    public int RemoveAllOf(int product)
    {
        int n = _warehouse[product].Total + _goodsIn[product].Total;
        _warehouse[product].Clear();
        _goodsIn[product].Clear();
        foreach (FixtureStock fixture in _fixtures.Values)
        {
            int here = 0;
            foreach (List<ShelfFacing> shelf in fixture.Shelves)
                foreach (ShelfFacing f in shelf)
                {
                    if (f.Product != product) continue;
                    here += f.Stock.Total;
                    f.Stock.Clear();
                }

            if (here == 0) continue;
            _shelfUnits[product] -= here;
            n += here;
            FixtureChanged?.Invoke(fixture.ObjectId);
        }

        if (n > 0) WarehouseChanged?.Invoke();
        return n;
    }

    /// <summary>True for products the store makes for itself (the bakery), which fill-up ordering leaves alone.</summary>
    public Func<int, bool>? MadeInStore { get; set; }

    /// <summary>
    /// Whole cases needed so the product's shelf space can be filled, allowing for what is already in the
    /// store or on its way, and for a day's sales going out of the door while the order is on the road.
    /// </summary>
    public int CasesToFill(int product)
    {
        if (MadeInStore?.Invoke(product) == true) return 0;
        int dailySales = SoldThisWeek(product) / Math.Clamp(_clock.Day + 1, 1, SalesDays);
        int missing = _shelfCapacity[product] + dailySales - _shelfUnits[product] - _warehouse[product].Total - _onOrder[product] - _goodsIn[product].Total;
        int size = _catalog[product].CaseSize;
        return missing <= 0 ? 0 : (missing + size - 1) / size;
    }

    /// <summary>
    /// Orders what is needed to fill the shelf space of the given products (or of every product on a
    /// shelf). Returns the cases bought, what they cost and the first reason something could not be ordered.
    /// </summary>
    public (int Cases, long CostPence, StockError FirstProblem) OrderToFill(IEnumerable<int>? products = null)
    {
        int cases = 0;
        long cost = 0;
        StockError problem = StockError.None;
        // What is closest to running out is ordered first, so when storage or money is short it is not
        // always the same departments, at the end of the catalogue, that go without.
        foreach (int product in EmptiestFirst(products ?? RangedProducts()))
        {
            int need = CasesToFill(product);
            if (need == 0) continue;
            // When storage is short, take what there is room for; the rest can follow after restocking.
            TemperatureClass storage = _catalog[product].Storage;
            int room = StorageCapacityCases(storage) - StorageUsedCases(storage);
            if (room > 0 && room < need)
            {
                need = room;
                if (problem == StockError.None) problem = StockError.WarehouseFull;
            }

            long price = OrderCost(product, need);
            StockResult r = OrderCases(product, need);
            if (r.Ok)
            {
                cases += need;
                cost += price;
            }
            else if (problem == StockError.None)
            {
                problem = r.Error;
            }
        }

        return (cases, cost, problem);
    }

    private List<int> EmptiestFirst(IEnumerable<int> products)
    {
        var order = new List<(double Cover, int Product)>();
        foreach (int p in products)
        {
            int held = _shelfUnits[p] + _warehouse[p].Total + _onOrder[p] + _goodsIn[p].Total;
            order.Add((_shelfCapacity[p] == 0 ? 1.0 : (double)held / _shelfCapacity[p], p));
        }

        order.Sort();
        var sorted = new List<int>(order.Count);
        foreach ((double _, int p) in order) sorted.Add(p);
        return sorted;
    }

    private IEnumerable<int> RangedProducts()
    {
        for (int i = 0; i < _shelfCapacity.Length; i++)
            if (_shelfCapacity[i] > 0) yield return i;
    }

    /// <summary>The products that have a place on the given fixture.</summary>
    public IEnumerable<int> ProductsOn(int objectId)
    {
        if (!_fixtures.TryGetValue(objectId, out FixtureStock? fixture)) yield break;
        var seen = new HashSet<int>();
        foreach (List<ShelfFacing> shelf in fixture.Shelves)
            foreach (ShelfFacing f in shelf)
                if (seen.Add(f.Product)) yield return f.Product;
    }

    /// <summary>Puts stock into the warehouse without payment or capacity checks (deliveries, loading a save).</summary>
    public void Receive(int product, int units, int expiryDay)
    {
        _warehouse[product].Add(units, expiryDay);
        WarehouseChanged?.Invoke();
    }

    // ---- moving stock ----

    /// <summary>Fills one facing from the warehouse, up to <paramref name="maxUnits"/>. Returns the units moved.</summary>
    public int RestockFacing(int objectId, int shelf, int product, int maxUnits = int.MaxValue)
    {
        if (!_fixtures.TryGetValue(objectId, out FixtureStock? fixture)) return 0;
        ShelfFacing? facing = fixture.Shelves[shelf].Find(f => f.Product == product);
        if (facing is null) return 0;
        int want = Math.Min(maxUnits, facing.Capacity - facing.Stock.Total);
        if (want <= 0) return 0;
        int moved = _warehouse[product].MoveTo(facing.Stock, want);
        if (moved == 0) return 0;
        _shelfUnits[product] += moved;
        FixtureChanged?.Invoke(objectId);
        WarehouseChanged?.Invoke();
        return moved;
    }

    /// <summary>How many more units a facing can take, or 0 if the product is not on that shelf.</summary>
    public int Deficit(int objectId, int shelf, int product)
    {
        if (!_fixtures.TryGetValue(objectId, out FixtureStock? fixture) || shelf < 0 || shelf >= fixture.Shelves.Length) return 0;
        ShelfFacing? facing = fixture.Shelves[shelf].Find(f => f.Product == product);
        return facing is null ? 0 : Math.Max(0, facing.Capacity - facing.Stock.Total);
    }

    /// <summary>Takes units out of the warehouse to be carried to a shelf, oldest first. The lots keep their dates.</summary>
    public LotList TakeFromWarehouse(int product, int qty)
    {
        var carried = new LotList();
        if (qty > 0 && _warehouse[product].MoveTo(carried, qty) > 0) WarehouseChanged?.Invoke();
        return carried;
    }

    /// <summary>Puts carried stock on a shelf. Anything that no longer fits goes back to the warehouse. Returns the units shelved.</summary>
    public int PutOnShelf(int objectId, int shelf, int product, LotList carried)
    {
        int shelved = 0;
        if (_fixtures.TryGetValue(objectId, out FixtureStock? fixture) && shelf >= 0 && shelf < fixture.Shelves.Length)
        {
            ShelfFacing? facing = fixture.Shelves[shelf].Find(f => f.Product == product);
            if (facing is not null)
            {
                shelved = carried.MoveTo(facing.Stock, Math.Max(0, facing.Capacity - facing.Stock.Total));
                _shelfUnits[product] += shelved;
                if (shelved > 0) FixtureChanged?.Invoke(objectId);
            }
        }

        if (carried.Total > 0)
        {
            carried.MoveTo(_warehouse[product], carried.Total);
            WarehouseChanged?.Invoke();
        }

        return shelved;
    }

    /// <summary>Fills every shelf of a fixture from the warehouse. Returns the units moved.</summary>
    public int RestockFixture(int objectId)
    {
        if (!_fixtures.TryGetValue(objectId, out FixtureStock? fixture)) return 0;
        int moved = 0;
        for (int shelf = 0; shelf < fixture.Shelves.Length; shelf++)
            foreach (ShelfFacing f in fixture.Shelves[shelf])
                moved += RestockFacing(objectId, shelf, f.Product);
        return moved;
    }

    public int RestockAll()
    {
        int moved = 0;
        foreach (int id in new List<int>(_fixtures.Keys)) moved += RestockFixture(id);
        return moved;
    }

    /// <summary>A customer takes units from a shelf. Returns how many they actually got.</summary>
    public int TakeFromShelf(int objectId, int shelf, int product, int qty)
    {
        if (!_fixtures.TryGetValue(objectId, out FixtureStock? fixture) || shelf < 0 || shelf >= fixture.Shelves.Length) return 0;
        ShelfFacing? facing = fixture.Shelves[shelf].Find(f => f.Product == product);
        if (facing is null) return 0;
        int taken = facing.Stock.Take(qty);
        if (taken == 0) return 0;
        _shelfUnits[product] -= taken;
        FixtureChanged?.Invoke(objectId);
        return taken;
    }

    /// <summary>
    /// Takes back goods a customer walked away from. Ambient goods go back into stock; chilled and frozen
    /// goods have been out of the cold chain and are written off.
    /// </summary>
    public void ReturnFromCustomer(int product, int qty)
    {
        if (qty <= 0) return;
        ProductDef p = _catalog[product];
        if (p.Storage != TemperatureClass.Ambient)
        {
            WastedUnits += qty;
            _finance.RecordWaste(qty * _costPrice[product]);
            return;
        }

        Receive(product, qty, _clock.Day + Math.Max(1, p.ShelfLifeDays / 2));
    }

    /// <summary>Throws away everything that went out of date before today. Returns the units wasted.</summary>
    public int RemoveExpired(int today)
    {
        int wasted = 0;
        long value = 0;
        for (int i = 0; i < _warehouse.Length; i++)
        {
            int n = _warehouse[i].RemoveExpired(today) + _goodsIn[i].RemoveExpired(today);
            wasted += n;
            value += n * _costPrice[i];
        }

        if (wasted > 0) WarehouseChanged?.Invoke();
        foreach (FixtureStock fixture in _fixtures.Values)
        {
            int here = 0;
            foreach (List<ShelfFacing> shelf in fixture.Shelves)
            {
                foreach (ShelfFacing f in shelf)
                {
                    int n = f.Stock.RemoveExpired(today);
                    if (n == 0) continue;
                    _shelfUnits[f.Product] -= n;
                    here += n;
                    value += n * _costPrice[f.Product];
                }
            }

            if (here > 0) FixtureChanged?.Invoke(fixture.ObjectId);
            wasted += here;
        }

        WastedUnits += wasted;
        if (value > 0) _finance.RecordWaste(value);
        return wasted;
    }

    /// <summary>The cost value of everything in the warehouse and on the shelves.</summary>
    public long StockValue()
    {
        long value = 0;
        for (int i = 0; i < _warehouse.Length; i++) value += (_warehouse[i].Total + _shelfUnits[i] + _goodsIn[i].Total + _onOrder[i]) * _costPrice[i];
        return value;
    }

    // ---- loading ----

    /// <summary>Puts stock directly on a facing when a save is loaded.</summary>
    internal void RestoreShelfStock(int objectId, int shelf, int product, int qty, int expiryDay)
    {
        ShelfFacing? facing = FixtureOf(objectId)?.Shelves[shelf].Find(f => f.Product == product);
        if (facing is null) return;
        int room = facing.Capacity - facing.Stock.Total;
        int onShelf = Math.Min(qty, room);
        facing.Stock.Add(onShelf, expiryDay);
        _shelfUnits[product] += onShelf;
        if (qty > onShelf) _warehouse[product].Add(qty - onShelf, expiryDay);
    }

    internal void RestoreWasted(long units) => WastedUnits = units;

    /// <summary>Takes over everything from the stock system of the same store on its previous plot.</summary>
    internal void AdoptState(StoreStock previous)
    {
        Array.Copy(previous._retailPrice, _retailPrice, _retailPrice.Length);
        Array.Copy(previous._costPrice, _costPrice, _costPrice.Length);
        Array.Copy(previous._shelfUnits, _shelfUnits, _shelfUnits.Length);
        Array.Copy(previous._shelfCapacity, _shelfCapacity, _shelfCapacity.Length);
        Array.Copy(previous._warehouse, _warehouse, _warehouse.Length);
        Array.Copy(previous._onOrder, _onOrder, _onOrder.Length);
        Array.Copy(previous._promotion, _promotion, _promotion.Length);
        Array.Copy(previous._sold, _sold, _sold.Length);
        Array.Copy(previous._soldEver, _soldEver, _soldEver.Length);
        Array.Copy(previous._goodsIn, _goodsIn, _goodsIn.Length);
        foreach ((int id, FixtureStock fixture) in previous._fixtures) _fixtures[id] = fixture;
        WastedUnits = previous.WastedUnits;
    }

    // ---- equipment coming and going ----

    private void OnObjectRemoved(PlacedObject obj)
    {
        if (!_fixtures.TryGetValue(obj.Id, out FixtureStock? fixture)) return;
        // The stock goes back to the warehouse; the plan is kept in case the removal is undone.
        foreach (List<ShelfFacing> shelf in fixture.Shelves)
        {
            foreach (ShelfFacing f in shelf)
            {
                _shelfUnits[f.Product] -= f.Stock.Total;
                _shelfCapacity[f.Product] -= f.Capacity;
                f.Stock.MoveTo(_warehouse[f.Product], f.Stock.Total);
            }
        }

        _fixtures.Remove(obj.Id);
        _removed[obj.Id] = fixture;
        WarehouseChanged?.Invoke();
        FixtureChanged?.Invoke(obj.Id);
    }

    private void OnObjectAdded(PlacedObject obj)
    {
        if (!_removed.Remove(obj.Id, out FixtureStock? fixture)) return;
        if (fixture.Shelves.Length != _building.DefOf(obj).ShelfCount) return;
        _fixtures[obj.Id] = fixture;
        foreach (List<ShelfFacing> shelf in fixture.Shelves)
            foreach (ShelfFacing f in shelf)
                _shelfCapacity[f.Product] += f.Capacity;
        FixtureChanged?.Invoke(obj.Id);
    }

    private bool TryGetStockable(int objectId, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out EquipmentDef? def)
    {
        def = null;
        if (!_building.Objects.TryGetValue(objectId, out PlacedObject? obj)) return false;
        def = _building.DefOf(obj);
        return def.IsStockable;
    }

    private static bool Contains(IReadOnlyList<string> list, string value)
    {
        foreach (string s in list)
            if (s == value) return true;
        return false;
    }
}
