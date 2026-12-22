using System;
using System.Collections.Generic;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Navigation;
using SupermarketTycoon.Core.Products;
using SupermarketTycoon.Core.Stock;
using SupermarketTycoon.Core.Time;

namespace SupermarketTycoon.Core.Customers;

public enum CustomerState
{
    /// <summary>Walking to the next shelf on the list.</summary>
    Shopping,

    /// <summary>Standing at a shelf choosing.</summary>
    Browsing,
    ToCheckout,
    Queueing,
    Paying,
    Leaving,
}

public enum LostSaleReason
{
    OutOfStock,
    NotStocked,
    TooExpensive,
    CouldNotReach,

    /// <summary>The counter that sells it had nobody serving.</summary>
    CounterClosed,
}

/// <summary>Why no customers are arriving, for the interface.</summary>
public enum TradingStatus
{
    Open,
    Closed,
    NothingOnShelves,
    NoCheckout,
    NoWayIn,
}

public readonly record struct BasketLine(int Product, int Qty, long PricePence);

/// <summary>One person in the store.</summary>
public sealed class Customer
{
    internal readonly List<Stop> Stops = new();
    internal readonly List<BasketLine> BasketLines = new();
    internal FlowField? Field;
    internal int FieldVersion = -1;
    internal NavCell Target;
    internal double Timer;
    internal int StopIndex;

    public required int Id { get; init; }
    public required string Name { get; init; }
    public required CustomerProfile Profile { get; init; }

    /// <summary>Position in metres.</summary>
    public float X { get; internal set; }
    public float Z { get; internal set; }

    /// <summary>Unit vector of the way they are facing.</summary>
    public float DirX { get; internal set; }
    public float DirZ { get; internal set; } = 1f;

    public CustomerState State { get; internal set; }
    public double Satisfaction { get; internal set; } = 70;
    public long BudgetPence { get; init; }
    public long BasketValuePence { get; internal set; }
    public int BasketUnits { get; internal set; }
    public IReadOnlyList<BasketLine> Basket => BasketLines;

    /// <summary>What they paid at the till, once they have.</summary>
    public long PaidPence { get; internal set; }
    public int UnitsBought { get; internal set; }

    /// <summary>How many different things they came for.</summary>
    public int ListLength { get; internal set; }
    public int ItemsFound { get; internal set; }
    public int ItemsMissed { get; internal set; }

    /// <summary>The checkout they are heading for or standing at, or 0.</summary>
    /// <summary>True for a member of the store's loyalty scheme.</summary>
    public bool HasCard { get; internal set; }

    /// <summary>True for someone using a scan-as-you-shop handset: nothing to scan at the till.</summary>
    public bool ScansAsTheyShop { get; internal set; }
    internal bool FeltCrowded;

    public int CheckoutId { get; internal set; }
    public double QueueWait { get; internal set; }

    /// <summary>Their latest thought, in plain words.</summary>
    public string Thought { get; internal set; } = "";

    internal struct Stop
    {
        public int Subgroup, ObjectId, Shelf, Product, Qty;
        public NavCell Cell;
        public bool Retried;
    }
}

/// <summary>One checkout and the people at it.</summary>
public sealed class CheckoutLane
{
    internal readonly List<Customer> QueueList = new();

    public required int ObjectId { get; init; }
    public required EquipmentDef Def { get; init; }
    internal NavCell Cell;
    internal float FrontX, FrontZ, NormalX, NormalZ;
    internal int Approaching;
    internal double ServiceLeft;
    internal int CashierId;
    internal double SpeedFactor = 1.0;

    /// <summary>True while the cashier is about to leave: nobody new joins, the queue is seen out.</summary>
    public bool Closing { get; internal set; }

    /// <summary>The cashier on this till, or 0.</summary>
    public int Cashier => CashierId;

    public IReadOnlyList<Customer> Queue => QueueList;
    public int ServedToday { get; internal set; }

    /// <summary>False for a staffed till with no cashier standing at it.</summary>
    public bool IsOpen { get; internal set; }
}

/// <summary>Today's customer numbers.</summary>
public sealed class CustomerStats
{
    public int Entered { get; internal set; }
    public int Served { get; internal set; }
    public int LeftEmptyHanded { get; internal set; }
    public int WalkedOutOfQueue { get; internal set; }
    /// <summary>Units walked out of the door without being paid for.</summary>
    public int StolenUnits { get; internal set; }

    /// <summary>Shoplifters stopped at the door.</summary>
    public int ThievesCaught { get; internal set; }

    /// <summary>Times nobody was there to approve an age-restricted sale at a self-service till.</summary>
    public int AgeRefusals { get; internal set; }

    /// <summary>Takings from loyalty card holders.</summary>
    public long CardSalesPence { get; internal set; }

    public int[] LostSales { get; } = new int[Enum.GetValues<LostSaleReason>().Length];
    public double SatisfactionSum { get; internal set; }
    public int Departed { get; internal set; }
    public double AverageSatisfaction => Departed == 0 ? 0 : SatisfactionSum / Departed;

    internal void Reset()
    {
        StolenUnits = 0;
        ThievesCaught = 0;
        AgeRefusals = 0;
        CardSalesPence = 0;
        Entered = Served = LeftEmptyHanded = WalkedOutOfQueue = Departed = 0;
        SatisfactionSum = 0;
        Array.Clear(LostSales);
    }
}

/// <summary>
/// Every customer: arrivals through the day, shopping lists, choosing between products, walking the
/// store, queueing, paying and leaving. Customers are real individuals on the walking grid; what they
/// take comes off the actual shelves and what they pay goes into the day's ledger.
/// </summary>
public sealed class CustomerSystem
{
    private const double BrowseMinutes = 0.6;
    private const float QueueSpacing = 0.6f;
    private const int MaxThoughts = 60;

    /// <summary>Share of a day's customers arriving in each hour, relative to the busiest hour.</summary>
    private static readonly double[] HourCurve =
    {
        0, 0, 0, 0, 0, 0, 0.15, 0.35, 0.55, 0.6, 0.7, 0.85, 1.0, 0.95, 0.75, 0.7, 0.8, 1.0, 0.95, 0.7, 0.5, 0.35, 0.2, 0,
    };

    private readonly BuildingModel _building;
    private readonly NavGrid _nav;
    private readonly StoreStock _stock;
    private readonly Finance _finance;
    private readonly GameClock _clock;
    private readonly ProductCatalog _catalog;
    private readonly Random _rng;
    private readonly List<Customer> _customers = new();
    private readonly Dictionary<int, CheckoutLane> _lanes = new();
    private readonly Dictionary<(int ObjectId, bool Back), NavCell?> _access = new();
    private readonly List<string> _thoughts = new();
    private readonly bool[] _ageRestricted;
    private readonly double[] _subgroupWeight;
    private double _subgroupWeightTotal;
    private int _seenVersion = -1;
    private const float WaysInSpacing = 4f;
    private NavCell? _street;
    private readonly List<NavCell> _waysIn = new();   // _street and other squares along the same edge
    private double _arrivalDebt;
    private double _appealTimer;
    private int _inStockProducts;
    private int _indoorTiles;
    private int _nextId = 1;
    private bool _resync = true;
    private int[] _crowd = Array.Empty<int>();

    public CustomerSystem(BuildingModel building, NavGrid nav, StoreStock stock, Finance finance, GameClock clock, int seed)
    {
        _building = building;
        _nav = nav;
        _stock = stock;
        _finance = finance;
        _clock = clock;
        _catalog = stock.Catalog;
        _rng = new Random(seed);
        building.FloorChanged += _ => _resync = true;

        // How often each subgroup appears on a shopping list: the demand of its products added up.
        _subgroupWeight = new double[_catalog.Subgroups.Count];
        foreach (ProductDef p in _catalog.Products) _subgroupWeight[p.Subgroup] = Math.Max(_subgroupWeight[p.Subgroup], p.BaseDemand);
        foreach (double w in _subgroupWeight) _subgroupWeightTotal += w;
        _ageRestricted = new bool[_catalog.Departments.Count];
        for (int d = 0; d < _ageRestricted.Length; d++) _ageRestricted[d] = _catalog.Departments[d].Id == "alcohol";
    }

    public IReadOnlyList<Customer> Customers => _customers;
    public IReadOnlyDictionary<int, CheckoutLane> Lanes => _lanes;
    public CustomerStats Today { get; } = new();

    /// <summary>What people think of the store, 0 to 100. It follows the satisfaction of departing customers.</summary>
    public double Reputation { get; internal set; } = 50;

    public long ServedAllTime { get; internal set; }

    /// <summary>Recent customer thoughts, newest last.</summary>
    public IReadOnlyList<string> Thoughts => _thoughts;

    public TradingStatus Status { get; private set; } = TradingStatus.Closed;

    /// <summary>How clean the store is, 0 to 100. Footfall wears it down; cleaners bring it back.</summary>
    public double Cleanliness { get; internal set; } = 100;

    /// <summary>Called by cleaners as they work.</summary>
    public void Clean(double amount) => Cleanliness = Math.Clamp(Cleanliness + amount, 0, 100);

    /// <summary>Where people come in from and leave to: the edge of the plot nearest a checkout. Null if the store cannot be reached.</summary>
    public NavCell? StreetCell
    {
        get
        {
            Sync();
            return _street;
        }
    }

    // Opening hours, in minutes after midnight.
    public int OpensAt { get; set; } = 7 * 60;
    public int ClosesAt { get; set; } = 22 * 60;
    public int SundayOpensAt { get; set; } = 10 * 60;
    public int SundayClosesAt { get; set; } = 16 * 60;

    /// <summary>Raised when a customer has paid: the customer and the total in pence.</summary>
    public event Action<Customer, long>? Paid;

    /// <summary>
    /// Sets the opening hours, in minutes after midnight. Under the Sunday trading law a large store's
    /// Sunday hours are kept within 10:00 to 18:00 and to six hours at most.
    /// </summary>
    public void SetHours(int opens, int closes, int sundayOpens, int sundayCloses)
    {
        OpensAt = Math.Clamp(opens, 0, 24 * 60);
        ClosesAt = Math.Clamp(closes, OpensAt, 24 * 60);
        SundayOpensAt = Math.Clamp(sundayOpens, 0, 24 * 60);
        SundayClosesAt = Math.Clamp(sundayCloses, SundayOpensAt, 24 * 60);
        ApplySundayLaw();
    }

    /// <summary>Brings the Sunday hours within the law, if it applies to this store.</summary>
    public void ApplySundayLaw()
    {
        if (!SundayTradingRules || !IsLargeStore) return;
        SundayOpensAt = Math.Clamp(SundayOpensAt, 10 * 60, 18 * 60);
        SundayClosesAt = Math.Clamp(SundayClosesAt, SundayOpensAt, Math.Min(18 * 60, SundayOpensAt + 6 * 60));
    }

    /// <summary>True on the two days a large store must stay shut by law.</summary>
    public bool ClosedByLawToday => SundayTradingRules && IsLargeStore && Time.Calendar.For(_clock.Date).LargeStoresClosed;

    public bool IsOpenNow
    {
        get
        {
            if (ClosedByLawToday) return false;
            bool sunday = _clock.DayOfWeek == DayOfWeek.Sunday;
            double m = _clock.MinuteOfDay;
            return m >= (sunday ? SundayOpensAt : OpensAt) && m < (sunday ? SundayClosesAt : ClosesAt);
        }
    }

    // ---- hooks set by the other systems ----

    /// <summary>Equipment that is broken down: a till in this set serves nobody.</summary>
    public HashSet<int> OutOfOrder { get; } = new();

    /// <summary>Serve-over counters with nobody behind them. Customers cannot buy from these.</summary>
    public HashSet<int> UnstaffedCounters { get; } = new();

    /// <summary>Staff at work in the store now, for approving age-restricted sales at self-service.</summary>
    public int StaffOnFloor { get; set; }

    /// <summary>A security guard is at work.</summary>
    public bool GuardOnDuty { get; set; }

    /// <summary>Chance that a customer with a basket tries to leave without paying.</summary>
    public double TheftChance { get; set; } = 0.012;

    /// <summary>Share of arriving customers who hold the store's loyalty card (0 when there is no scheme).</summary>
    public double CardShare { get; set; }

    /// <summary>Share of arriving customers using scan-as-you-shop handsets (0 until it is researched).</summary>
    public double ScanAsYouShopShare { get; set; }

    /// <summary>Multiplier on every till's speed (research).</summary>
    public double CheckoutSpeedBonus { get; set; } = 1.0;

    /// <summary>Sunday trading law applies: a large store may open for six hours between 10:00 and 18:00 on a Sunday and not at all on Easter Sunday or Christmas Day.</summary>
    public bool SundayTradingRules { get; set; } = true;

    /// <summary>Sales floor above which the Sunday trading law applies, in square metres.</summary>
    public const int LargeStoreTiles = 280;

    public bool IsLargeStore => _indoorTiles > LargeStoreTiles;

    /// <summary>Raised when stock is stolen: units and their cost.</summary>
    public event Action<int, long>? Stolen;

    /// <summary>The market's effect on footfall: events, the season and how the store compares with its competitors. 1 is normal.</summary>
    public double DemandFactor { get; set; } = 1.0;

    /// <summary>Customers expected per hour right now, before anyone is turned away by a full store.</summary>
    public double ArrivalsPerHour
    {
        get
        {
            double appeal = 4.0 * Math.Sqrt(_inStockProducts);
            double day = _clock.DayOfWeek switch { DayOfWeek.Saturday => 1.25, DayOfWeek.Friday => 1.1, DayOfWeek.Sunday => 1.0, _ => 0.9 };
            return appeal * HourCurve[Math.Clamp(_clock.Hour, 0, 23)] * day * (0.4 + Reputation / 50.0 * 0.6) * DemandFactor;
        }
    }

    /// <summary>Most customers the store holds at once: one for every 2.5 m² of indoor floor.</summary>
    public int Capacity => (int)(_indoorTiles / 4.5);

    internal void StartDay() => Today.Reset();

    // ------------------------------------------------------------------------------------------------
    // The step
    // ------------------------------------------------------------------------------------------------

    public void Update(double minutes)
    {
        if (minutes <= 0) return;
        Sync();
        _appealTimer -= minutes;
        if (_appealTimer <= 0)
        {
            _appealTimer = 5;
            RefreshAppeal();
        }

        Spawn(minutes);
        CountCrowd();
        Cleanliness = Math.Max(0, Cleanliness - 0.004 * _customers.Count * minutes);
        for (int i = _customers.Count - 1; i >= 0; i--)
        {
            Customer c = _customers[i];
            if (!Step(c, minutes)) continue;
            Depart(c);
            _customers.RemoveAt(i);
        }

        foreach (CheckoutLane lane in _lanes.Values) Serve(lane, minutes);
    }

    private void Sync()
    {
        if (_seenVersion == _nav.Version && !_resync) return;
        _seenVersion = _nav.Version;
        _resync = false;
        _access.Clear();

        // Checkouts come and go with the building.
        var seen = new HashSet<int>();
        foreach (PlacedObject o in _building.Objects.Values)
        {
            EquipmentDef def = _building.DefOf(o);
            if (def.Checkout == CheckoutKind.None) continue;
            seen.Add(o.Id);
            if (!_lanes.TryGetValue(o.Id, out CheckoutLane? lane))
                _lanes[o.Id] = lane = new CheckoutLane { ObjectId = o.Id, Def = def, IsOpen = def.Checkout != CheckoutKind.Staffed };
            (float fx, float fz, float nx, float nz) = FrontPoint(o, back: false);
            lane.FrontX = fx;
            lane.FrontZ = fz;
            lane.NormalX = nx;
            lane.NormalZ = nz;
            lane.Cell = AccessCell(o.Id, false) ?? new NavCell(-1, -1);
        }

        foreach (int id in new List<int>(_lanes.Keys))
        {
            if (seen.Contains(id)) continue;
            foreach (Customer c in _lanes[id].QueueList)
            {
                c.State = CustomerState.ToCheckout;
                c.CheckoutId = 0;
            }

            _lanes.Remove(id);
        }

        _indoorTiles = 0;
        for (int z = 0; z < _building.DepthTiles; z++)
            for (int x = 0; x < _building.WidthTiles; x++)
                if (_building.HasIndoorFloor(new TilePos(x, z))) _indoorTiles++;

        _street = FindStreet();
        FindWaysIn();
        RefreshAppeal();
    }

    /// <summary>The square on the edge of the plot with the shortest walk to a checkout: where customers appear and leave.</summary>
    private NavCell? FindStreet()
    {
        FlowField? field = null;
        foreach (CheckoutLane lane in _lanes.Values)
        {
            field = _nav.FieldTo(lane.Cell);
            if (field is not null) break;
        }

        if (field is null) return null;
        NavCell? best = null;
        int bestDistance = FlowField.Unreachable;
        void Consider(int x, int z)
        {
            var c = new NavCell(x, z);
            int d = field.Distance(c);
            if (d >= bestDistance) return;
            bestDistance = d;
            best = c;
        }

        for (int x = 0; x < _nav.Width; x++)
        {
            Consider(x, 0);
            Consider(x, _nav.Depth - 1);
        }

        for (int z = 0; z < _nav.Depth; z++)
        {
            Consider(0, z);
            Consider(_nav.Width - 1, z);
        }

        return best;
    }

    /// <summary>
    /// Several squares along the edge of the plot that are nearly as handy as the nearest one, so that
    /// customers come and go from different directions rather than in single file.
    /// </summary>
    private void FindWaysIn()
    {
        _waysIn.Clear();
        if (_street is not { } street) return;
        _waysIn.Add(street);
        if (_nav.FieldTo(street) is not { } field) return;
        bool alongX = street.Z == 0 || street.Z == _nav.Depth - 1;
        int step = (int)MathF.Round(WaysInSpacing / NavCell.Size);
        foreach (int side in new[] { -1, 1 })
        {
            int found = 0;
            for (int i = 1; i <= 8 && found < 2; i++)
            {
                var c = alongX ? new NavCell(street.X + side * i * step, street.Z) : new NavCell(street.X, street.Z + side * i * step);
                if (!_nav.InGrid(c)) break;
                // Only where there is a straight walk along the edge (not round the back of a wall), and not across the parking bays.
                if (!_nav.IsWalkable(c) || !field.Reaches(c) || field.Metres(c) > i * WaysInSpacing * 1.5f) continue;
                (float x, float z) = c.Centre;
                if (_building.GetZone(new TilePos((int)x, (int)z)) == ZoneType.CarPark) continue;
                _waysIn.Add(c);
                found++;
            }
        }
    }

    /// <summary>Where this customer comes from and goes back to.</summary>
    private NavCell WayInOf(Customer c) => _waysIn[c.Id % _waysIn.Count];

    private void RefreshAppeal()
    {
        _inStockProducts = 0;
        for (int i = 0; i < _catalog.Count; i++)
            if (_stock.ShelfUnits(i) > 0) _inStockProducts++;

        bool anyLane = false;
        foreach (CheckoutLane lane in _lanes.Values) anyLane |= lane.IsOpen && _nav.InGrid(lane.Cell);
        Status = !IsOpenNow ? TradingStatus.Closed
            : !anyLane ? TradingStatus.NoCheckout
            : _street is null ? TradingStatus.NoWayIn
            : _inStockProducts == 0 ? TradingStatus.NothingOnShelves
            : TradingStatus.Open;
    }

    // ------------------------------------------------------------------------------------------------
    // Arrivals and shopping lists
    // ------------------------------------------------------------------------------------------------

    private void Spawn(double minutes)
    {
        if (!IsOpenNow)
        {
            Status = TradingStatus.Closed;
            return;
        }

        if (Status == TradingStatus.Closed) RefreshAppeal();
        if (Status != TradingStatus.Open || _street is null) return;

        _arrivalDebt += ArrivalsPerHour / 60.0 * minutes;
        while (_arrivalDebt >= 1)
        {
            _arrivalDebt -= 1;
            if (_customers.Count >= Capacity) continue;   // the store looks packed; they go elsewhere
            Enter();
        }
    }

    /// <summary>Brings one customer in from the street, whatever the time or the arrival rate. Null if the store cannot be reached.</summary>
    public Customer? Enter(CustomerProfile? profile = null)
    {
        Sync();
        if (_street is null) return null;
        profile ??= CustomerProfile.Pick(_rng);
        int id = _nextId++;
        (float sx, float sz) = _waysIn[id % _waysIn.Count].Centre;
        var c = new Customer
        {
            Id = id,
            Name = PersonNames.Random(_rng),
            Profile = profile,
            BudgetPence = _rng.Next(profile.MinBudgetPence, profile.MaxBudgetPence + 1),
            X = sx,
            Z = sz,
            State = CustomerState.Shopping,
        };
        c.HasCard = _rng.NextDouble() < CardShare;
        c.ScansAsTheyShop = _rng.NextDouble() < ScanAsYouShopShare;
        WriteList(c);
        _customers.Add(c);
        Today.Entered++;
        _finance.Today.Customers++;
        if (c.Stops.Count == 0) FinishShopping(c);
        else Head(c, c.Stops[0].Cell);
        return c;
    }

    /// <summary>Decides what the customer came for and where each thing is, nearest first.</summary>
    private void WriteList(Customer c)
    {
        int count = _rng.Next(c.Profile.MinItems, c.Profile.MaxItems + 1);
        var wanted = new HashSet<int>();
        for (int i = 0; i < count * 3 && wanted.Count < count; i++) wanted.Add(PickSubgroup());
        c.ListLength = wanted.Count;

        foreach (int subgroup in wanted)
        {
            int qty = 1 + (_rng.NextDouble() < 0.35 ? _rng.Next(0, c.Profile.MaxQuantity) : 0);
            if (Choose(c, subgroup, out Customer.Stop stop, out LostSaleReason reason))
            {
                stop.Qty = qty;
                c.Stops.Add(stop);
            }
            else
            {
                Miss(c, subgroup, reason);
            }
        }

        // Visit the shelves in a sensible order: always the nearest one next.
        float x = c.X, z = c.Z;
        for (int i = 0; i < c.Stops.Count; i++)
        {
            int best = i;
            float bestDistance = float.MaxValue;
            for (int j = i; j < c.Stops.Count; j++)
            {
                (float sx, float sz) = c.Stops[j].Cell.Centre;
                float d = MathF.Abs(sx - x) + MathF.Abs(sz - z);
                if (d >= bestDistance) continue;
                bestDistance = d;
                best = j;
            }

            (c.Stops[i], c.Stops[best]) = (c.Stops[best], c.Stops[i]);
            (x, z) = c.Stops[i].Cell.Centre;
        }
    }

    private int PickSubgroup()
    {
        double roll = _rng.NextDouble() * _subgroupWeightTotal;
        for (int i = 0; i < _subgroupWeight.Length; i++)
        {
            roll -= _subgroupWeight[i];
            if (roll <= 0) return i;
        }

        return _subgroupWeight.Length - 1;
    }

    /// <summary>
    /// Picks which product of a subgroup the customer will buy and from which shelf, weighing price,
    /// quality, brand, and how well the shelf shows the product off.
    /// </summary>
    private bool Choose(Customer c, int subgroup, out Customer.Stop stop, out LostSaleReason reason)
    {
        stop = default;
        CustomerProfile profile = c.Profile;
        FlowField? fromStreet = _street is null ? null : _nav.FieldTo(_street.Value);
        bool ranged = false, inStock = false, affordable = false, counterShut = false;
        double total = 0;
        var options = new List<(Customer.Stop Stop, double Weight)>();

        foreach (FixtureStock fixture in _stock.Fixtures.Values)
        {
            if (!_building.Objects.TryGetValue(fixture.ObjectId, out PlacedObject? obj)) continue;
            EquipmentDef def = _building.DefOf(obj);
            for (int shelf = 0; shelf < fixture.Shelves.Length; shelf++)
            {
                foreach (ShelfFacing facing in fixture.Shelves[shelf])
                {
                    ProductDef p = _catalog[facing.Product];
                    if (p.Subgroup != subgroup) continue;
                    ranged = true;
                    if (facing.Stock.Total == 0) continue;
                    if (UnstaffedCounters.Contains(fixture.ObjectId))
                    {
                        counterShut = true;
                        continue;
                    }

                    inStock = true;
                    long price = _stock.SellingPrice(p.Index, c.HasCard);
                    Promotion offer = _stock.PromotionOn(p.Index);
                    double over = (double)price / p.RrpPence - 1.0;
                    if (over > profile.MaxOverRrp) continue;
                    affordable = true;
                    (ShelfLevelDef level, bool back) = StoreStock.ShelfOf(def, shelf);
                    NavCell? cell = AccessCell(fixture.ObjectId, back);
                    if (cell is null || fromStreet is null || !fromStreet.Reaches(cell.Value) || IsStaffOnly(cell.Value)) continue;

                    double weight = p.BaseDemand
                                    * profile.TierWeights[(int)p.Tier]
                                    * Math.Exp(-profile.PriceSensitivity * over * 4.0)
                                    * (0.6 + 0.8 * p.Quality * profile.QualityPreference)
                                    * ShelfAppeal(level, def)
                                    * PromotionInfo.Pull(offer, c.HasCard);
                    if (weight <= 0) continue;
                    options.Add((new Customer.Stop { Subgroup = subgroup, ObjectId = fixture.ObjectId, Shelf = shelf, Product = p.Index, Cell = cell.Value }, weight));
                    total += weight;
                }
            }
        }

        reason = !ranged ? LostSaleReason.NotStocked : !inStock ? (counterShut ? LostSaleReason.CounterClosed : LostSaleReason.OutOfStock) : !affordable ? LostSaleReason.TooExpensive : LostSaleReason.CouldNotReach;
        if (options.Count == 0) return false;
        double roll = _rng.NextDouble() * total;
        foreach ((Customer.Stop option, double weight) in options)
        {
            roll -= weight;
            if (roll > 0) continue;
            stop = option;
            return true;
        }

        stop = options[^1].Stop;
        return true;
    }

    /// <summary>Eye-level shelves sell best and floor-level worst; promotional equipment adds its own bonus.</summary>
    public static double ShelfAppeal(ShelfLevelDef level, EquipmentDef def)
    {
        double height = level.HeightM >= 0.85f && level.HeightM <= 1.45f ? 1.3 : level.HeightM < 0.3f ? 0.8 : 1.0;
        return height * def.MerchandisingBonus;
    }

    private void Miss(Customer c, int subgroup, LostSaleReason reason)
    {
        c.ItemsMissed++;
        Today.LostSales[(int)reason]++;
        string what = _catalog.Subgroups[subgroup].Name.ToLowerInvariant();
        // One thing missing from a trolley-load matters less than one missing from a list of three.
        double share = Math.Min(1.0, 5.0 / Math.Max(1, c.ListLength));
        switch (reason)
        {
            case LostSaleReason.OutOfStock:
                c.Satisfaction -= 8 * share;
                Think(c, $"The {what} had sold out.");
                break;
            case LostSaleReason.NotStocked:
                c.Satisfaction -= 4 * share;
                Think(c, $"They don't sell {what} here.");
                break;
            case LostSaleReason.TooExpensive:
                c.Satisfaction -= 6 * share;
                Think(c, $"The {what} was too expensive.");
                break;
            case LostSaleReason.CounterClosed:
                c.Satisfaction -= 7 * share;
                Think(c, $"There was nobody serving at the counter for {what}.");
                break;
            default:
                c.Satisfaction -= 6 * share;
                Think(c, $"I couldn't get to the {what}.");
                break;
        }
    }

    private void Think(Customer c, string text)
    {
        c.Thought = text;
        _thoughts.Add($"{_clock.TimeText}  {c.Name} ({c.Profile.Name.ToLowerInvariant()}): {text}");
        if (_thoughts.Count > MaxThoughts) _thoughts.RemoveAt(0);
    }

    // ------------------------------------------------------------------------------------------------
    // One customer, one step. Returns true when they have left the plot.
    // ------------------------------------------------------------------------------------------------

    private bool Step(Customer c, double minutes)
    {
        switch (c.State)
        {
            case CustomerState.Shopping:
            {
                WalkResult r = Walk(c, minutes);
                if (r == WalkResult.Arrived)
                {
                    Customer.Stop stop = c.Stops[c.StopIndex];
                    Face(c, stop.ObjectId);
                    c.State = CustomerState.Browsing;
                    c.Timer = BrowseMinutes * (0.6 + _rng.NextDouble() * 0.8);
                }
                else if (r == WalkResult.Stuck)
                {
                    Miss(c, c.Stops[c.StopIndex].Subgroup, LostSaleReason.CouldNotReach);
                    NextStop(c);
                }

                return false;
            }

            case CustomerState.Browsing:
                c.Timer -= minutes;
                if (c.Timer > 0) return false;
                TakeFromShelf(c);
                if (c.State == CustomerState.Browsing) NextStop(c);
                return false;

            case CustomerState.ToCheckout:
            {
                if (c.CheckoutId == 0 || !_lanes.ContainsKey(c.CheckoutId))
                {
                    ChooseCheckout(c);
                    return false;
                }

                WalkResult r = Walk(c, minutes);
                if (r == WalkResult.Arrived)
                {
                    CheckoutLane lane = _lanes[c.CheckoutId];
                    lane.Approaching = Math.Max(0, lane.Approaching - 1);
                    lane.QueueList.Add(c);
                    c.State = CustomerState.Queueing;
                    c.QueueWait = 0;
                }
                else if (r == WalkResult.Stuck)
                {
                    _lanes[c.CheckoutId].Approaching = Math.Max(0, _lanes[c.CheckoutId].Approaching - 1);
                    c.CheckoutId = 0;
                    Abandon(c, "I couldn't get to a checkout.");
                }

                return false;
            }

            case CustomerState.Queueing:
            case CustomerState.Paying:
                StandInQueue(c, minutes);
                return false;

            default:
            {
                WalkResult r = Walk(c, minutes);
                return r != WalkResult.Walking;
            }
        }
    }

    private void NextStop(Customer c)
    {
        c.StopIndex++;
        if (c.StopIndex >= c.Stops.Count) FinishShopping(c);
        else
        {
            c.State = CustomerState.Shopping;
            Head(c, c.Stops[c.StopIndex].Cell);
        }
    }

    private void TakeFromShelf(Customer c)
    {
        Customer.Stop stop = c.Stops[c.StopIndex];
        long price = _stock.SellingPrice(stop.Product, c.HasCard);
        long room = c.BudgetPence - c.BasketValuePence;
        int want = (int)Math.Min(stop.Qty, price > 0 ? room / price : stop.Qty);
        if (want <= 0)
        {
            // Out of money: head for the tills with what they have.
            Think(c, "That's all I can afford today.");
            c.StopIndex = c.Stops.Count;
            FinishShopping(c);
            return;
        }

        int got = _stock.TakeFromShelf(stop.ObjectId, stop.Shelf, stop.Product, want);
        if (got == 0)
        {
            // Someone else took the last one. Look once for the same kind of thing elsewhere.
            if (!stop.Retried && Choose(c, stop.Subgroup, out Customer.Stop again, out _))
            {
                again.Qty = stop.Qty;
                again.Retried = true;
                c.Stops.Add(again);
            }
            else
            {
                Miss(c, stop.Subgroup, LostSaleReason.OutOfStock);
            }

            return;
        }

        AddToBasket(c, stop.Product, got, price);
        TakeOfferExtras(c, stop, got, price);
        c.ItemsFound++;
        c.Satisfaction = Math.Min(100, c.Satisfaction + 2);

        // An unplanned extra from the same unit, more likely from a promotional display.
        if (!_building.Objects.TryGetValue(stop.ObjectId, out PlacedObject? obj)) return;
        EquipmentDef def = _building.DefOf(obj);
        if (_rng.NextDouble() >= c.Profile.ImpulseChance * def.MerchandisingBonus) return;
        FixtureStock? fixture = _stock.FixtureOf(stop.ObjectId);
        if (fixture is null) return;
        int levels = def.Shelves.Count;
        bool back = stop.Shelf >= levels;
        var extras = new List<(int Shelf, int Product)>();
        for (int shelf = back ? levels : 0; shelf < (back ? levels * 2 : levels) && shelf < fixture.Shelves.Length; shelf++)
            foreach (ShelfFacing f in fixture.Shelves[shelf])
                if (f.Stock.Total > 0 && f.Product != stop.Product && _stock.SellingPrice(f.Product, c.HasCard) <= c.BudgetPence - c.BasketValuePence &&
                    (double)_stock.SellingPrice(f.Product, c.HasCard) / _catalog[f.Product].RrpPence - 1.0 <= c.Profile.MaxOverRrp)
                    extras.Add((shelf, f.Product));
        if (extras.Count == 0) return;
        (int extraShelf, int extraProduct) = extras[_rng.Next(extras.Count)];
        long extraPrice = _stock.SellingPrice(extraProduct, c.HasCard);
        if (_stock.TakeFromShelf(stop.ObjectId, extraShelf, extraProduct, 1) == 1) AddToBasket(c, extraProduct, 1, extraPrice);
    }

    /// <summary>
    /// Multi-buy offers: buy one get one free adds a free unit for each one paid for; three for two makes
    /// the basket up to a multiple of three where the shelf and the budget allow, with every third free.
    /// </summary>
    private void TakeOfferExtras(Customer c, Customer.Stop stop, int got, long price)
    {
        Promotion offer = _stock.PromotionOn(stop.Product);
        if (offer == Promotion.BuyOneGetOneFree)
        {
            int free = _stock.TakeFromShelf(stop.ObjectId, stop.Shelf, stop.Product, got);
            if (free > 0) AddToBasket(c, stop.Product, free, 0);
        }
        else if (offer == Promotion.ThreeForTwo)
        {
            // Pay for a second if they only wanted one, then the third is free.
            int paid = got;
            if (paid % 2 == 1 && price <= c.BudgetPence - c.BasketValuePence && _stock.TakeFromShelf(stop.ObjectId, stop.Shelf, stop.Product, 1) == 1)
            {
                AddToBasket(c, stop.Product, 1, price);
                paid++;
            }

            int free = _stock.TakeFromShelf(stop.ObjectId, stop.Shelf, stop.Product, paid / 2);
            if (free > 0) AddToBasket(c, stop.Product, free, 0);
        }
    }

    private static void AddToBasket(Customer c, int product, int qty, long price)
    {
        for (int i = 0; i < c.BasketLines.Count; i++)
        {
            if (c.BasketLines[i].Product != product || c.BasketLines[i].PricePence != price) continue;
            c.BasketLines[i] = c.BasketLines[i] with { Qty = c.BasketLines[i].Qty + qty };
            c.BasketValuePence += price * qty;
            c.BasketUnits += qty;
            return;
        }

        c.BasketLines.Add(new BasketLine(product, qty, price));
        c.BasketValuePence += price * qty;
        c.BasketUnits += qty;
    }

    private void FinishShopping(Customer c)
    {
        if (c.BasketUnits == 0)
        {
            c.Satisfaction -= 15;
            Today.LeftEmptyHanded++;
            Think(c, "I'm leaving with nothing.");
            Leave(c);
            return;
        }

        if (_rng.NextDouble() < TheftChance)
        {
            Shoplift(c);
            return;
        }

        c.State = CustomerState.ToCheckout;
        c.CheckoutId = 0;
        ChooseCheckout(c);
    }

    /// <summary>Heads for the door without paying. A guard on duty stops most of them and the goods go back.</summary>
    private void Shoplift(Customer c)
    {
        if (GuardOnDuty && _rng.NextDouble() < 0.75)
        {
            Today.ThievesCaught++;
            ReturnBasket(c);
            Think(c, "The security guard stopped me at the door.");
            Leave(c);
            return;
        }

        long value = 0;
        foreach (BasketLine line in c.BasketLines) value += line.Qty * _stock.CostPrice(line.Product);
        int units = c.BasketUnits;
        Today.StolenUnits += units;
        c.BasketLines.Clear();
        c.BasketValuePence = 0;
        c.BasketUnits = 0;
        _finance.RecordWaste(value);
        Stolen?.Invoke(units, value);
        Leave(c);
    }

    // ------------------------------------------------------------------------------------------------
    // Checkouts
    // ------------------------------------------------------------------------------------------------

    private void ChooseCheckout(Customer c)
    {
        CheckoutLane? best = null;
        double bestCost = double.MaxValue;
        var here = NavCell.At(c.X, c.Z);
        foreach (CheckoutLane lane in _lanes.Values)
        {
            if (!lane.IsOpen || lane.Closing || OutOfOrder.Contains(lane.ObjectId)) continue;
            FlowField? field = _nav.FieldTo(lane.Cell);
            if (field is null || !field.Reaches(here)) continue;
            // Each person ahead is worth a fair walk; people judge queues by length.
            double waiting = lane.QueueList.Count + lane.Approaching;
            double cost = waiting * 8.0 / Math.Max(0.5, lane.Def.ItemsPerMinute) + field.Metres(here) * 0.15;
            if (cost >= bestCost) continue;
            bestCost = cost;
            best = lane;
        }

        if (best is null)
        {
            Abandon(c, "There was no checkout open.");
            return;
        }

        best.Approaching++;
        c.CheckoutId = best.ObjectId;
        c.State = CustomerState.ToCheckout;
        Head(c, best.Cell);
    }

    private void StandInQueue(Customer c, double minutes)
    {
        if (!_lanes.TryGetValue(c.CheckoutId, out CheckoutLane? lane))
        {
            c.State = CustomerState.ToCheckout;
            c.CheckoutId = 0;
            return;
        }

        int place = lane.QueueList.IndexOf(c);
        if (place >= 0 && !lane.IsOpen)
        {
            // The till has shut. Find another.
            lane.QueueList.RemoveAt(place);
            place = -1;
        }

        if (place < 0)
        {
            c.State = CustomerState.ToCheckout;
            c.CheckoutId = 0;
            return;
        }

        // Shuffle up to their place in the line.
        int slot = Math.Min(place, 10);
        float tx = lane.FrontX + lane.NormalX * QueueSpacing * slot, tz = lane.FrontZ + lane.NormalZ * QueueSpacing * slot;
        float dx = tx - c.X, dz = tz - c.Z;
        float distance = MathF.Sqrt(dx * dx + dz * dz);
        float step = (float)(c.Profile.Speed * minutes);
        if (distance <= step || distance < 0.01f)
        {
            c.X = tx;
            c.Z = tz;
        }
        else
        {
            c.X += dx / distance * step;
            c.Z += dz / distance * step;
        }

        c.DirX = -lane.NormalX;
        c.DirZ = -lane.NormalZ;

        if (place == 0) return;   // being served: Serve() looks after them
        c.QueueWait += minutes;
        if (c.QueueWait <= c.Profile.Patience) return;
        lane.QueueList.Remove(c);
        c.CheckoutId = 0;
        Today.WalkedOutOfQueue++;
        Abandon(c, "The queue was far too long. I've left my shopping.");
    }

    private void Serve(CheckoutLane lane, double minutes)
    {
        if (lane.QueueList.Count == 0 || !lane.IsOpen || OutOfOrder.Contains(lane.ObjectId)) return;
        Customer c = lane.QueueList[0];
        if (c.State == CustomerState.Queueing)
        {
            // Wait until they have actually reached the till before starting to scan.
            float dx = lane.FrontX - c.X, dz = lane.FrontZ - c.Z;
            if (dx * dx + dz * dz > 0.05f) return;
            c.State = CustomerState.Paying;
            double scanning = c.ScansAsTheyShop ? 0 : c.BasketUnits / Math.Max(0.1, lane.Def.ItemsPerMinute);
            lane.ServiceLeft = (scanning + lane.Def.PaymentMinutes) / Math.Max(0.3, lane.SpeedFactor * CheckoutSpeedBonus);
            if (lane.Def.Checkout == CheckoutKind.SelfService) lane.ServiceLeft += ApproveAgeRestricted(c);
            return;
        }

        lane.ServiceLeft -= minutes;
        if (lane.ServiceLeft > 0) return;

        long total = c.BasketValuePence;
        _finance.Earn(LedgerCategory.Sales, total);
        foreach (BasketLine line in c.BasketLines)
        {
            _finance.Today.CostOfSales += line.Qty * _stock.CostPrice(line.Product);
            _stock.RecordSale(line.Product, line.Qty);
        }

        if (c.HasCard) Today.CardSalesPence += total;
        _finance.Today.Transactions++;
        _finance.Today.UnitsSold += c.BasketUnits;
        Today.Served++;
        ServedAllTime++;
        lane.ServedToday++;
        lane.QueueList.RemoveAt(0);
        c.CheckoutId = 0;
        if (c.QueueWait > c.Profile.Patience * 0.5)
        {
            c.Satisfaction -= 10;
            Think(c, "That queue took a while.");
        }
        else if (c.ItemsMissed == 0)
        {
            c.Satisfaction = Math.Min(100, c.Satisfaction + 8);
            Think(c, "Got everything on my list.");
        }

        c.BasketLines.Clear();   // the goods are theirs now
        c.PaidPence = total;
        c.UnitsBought = c.BasketUnits;
        c.BasketValuePence = 0;
        c.BasketUnits = 0;
        Paid?.Invoke(c, total);
        Leave(c);
    }

    /// <summary>
    /// Alcohol at a self-service till needs a member of staff to approve it. With somebody on the floor it
    /// takes half a minute; with nobody, the drinks are left behind. Returns the extra minutes.
    /// </summary>
    private double ApproveAgeRestricted(Customer c)
    {
        bool any = false;
        foreach (BasketLine line in c.BasketLines)
            if (_ageRestricted[_catalog[line.Product].Department]) any = true;
        if (!any) return 0;
        if (StaffOnFloor > 0) return 0.5;

        for (int i = c.BasketLines.Count - 1; i >= 0; i--)
        {
            BasketLine line = c.BasketLines[i];
            if (!_ageRestricted[_catalog[line.Product].Department]) continue;
            _stock.ReturnFromCustomer(line.Product, line.Qty);
            c.BasketValuePence -= line.PricePence * line.Qty;
            c.BasketUnits -= line.Qty;
            c.BasketLines.RemoveAt(i);
        }

        Today.AgeRefusals++;
        c.Satisfaction -= 10;
        Think(c, "Nobody came to approve my drinks, so I left them.");
        return 1.0;
    }

    /// <summary>Gives up: the basket is left behind and the customer walks out unhappy.</summary>
    private void Abandon(Customer c, string thought)
    {
        ReturnBasket(c);
        c.Satisfaction -= 30;
        Think(c, thought);
        Leave(c);
    }

    private void ReturnBasket(Customer c)
    {
        foreach (BasketLine line in c.BasketLines) _stock.ReturnFromCustomer(line.Product, line.Qty);
        c.BasketLines.Clear();
        c.BasketValuePence = 0;
        c.BasketUnits = 0;
    }

    private void Leave(Customer c)
    {
        c.State = CustomerState.Leaving;
        if (_street is not null) Head(c, WayInOf(c));
    }

    private void Depart(Customer c)
    {
        ReturnBasket(c);   // only ever non-empty if they were cut off on the way out
        // A grubby store takes the shine off the visit.
        double satisfaction = Math.Clamp(c.Satisfaction - (100 - Cleanliness) * 0.12, 0, 100);
        Today.Departed++;
        Today.SatisfactionSum += satisfaction;
        Reputation = Math.Clamp(Reputation + (satisfaction - Reputation) * 0.01, 0, 100);
    }

    /// <summary>
    /// Sends everyone home at once and puts their baskets back into stock. Used when the plot is replaced
    /// and when a game is saved, because people in the store are not part of a save.
    /// </summary>
    public IReadOnlyList<BasketLine> ClearCustomers(bool returnBaskets)
    {
        var lines = new List<BasketLine>();
        foreach (Customer c in _customers)
        {
            lines.AddRange(c.BasketLines);
            if (returnBaskets) ReturnBasket(c);
        }

        if (returnBaskets) _customers.Clear();
        foreach (CheckoutLane lane in _lanes.Values)
        {
            if (!returnBaskets) continue;
            lane.QueueList.Clear();
            lane.Approaching = 0;
        }

        return lines;
    }

    // ------------------------------------------------------------------------------------------------
    // Walking
    // ------------------------------------------------------------------------------------------------

    private void Head(Customer c, NavCell target)
    {
        c.Target = target;
        c.Field = _nav.FieldTo(target);
        c.FieldVersion = _nav.Version;
    }

    /// <summary>
    /// Zones marked as staff areas are out of bounds to customers: nothing shelved there is on sale.
    /// </summary>
    private bool IsStaffOnly(NavCell cell) =>
        _building.GetZone(new TilePos(cell.X * NavCell.FineCells / GridConstants.CellsPerTile, cell.Z * NavCell.FineCells / GridConstants.CellsPerTile))
            is ZoneType.Warehouse or ZoneType.StaffOnly or ZoneType.Office or ZoneType.LoadingYard;

    /// <summary>Counts the customers standing on each square metre, so that people can give one another room.</summary>
    private void CountCrowd()
    {
        int size = _building.WidthTiles * _building.DepthTiles;
        if (_crowd.Length != size) _crowd = new int[size];
        else Array.Clear(_crowd);
        foreach (Customer c in _customers)
        {
            int at = CrowdIndex(c.X, c.Z);
            if (at >= 0) _crowd[at]++;
        }
    }

    private int CrowdIndex(float x, float z)
    {
        int tx = (int)MathF.Floor(x), tz = (int)MathF.Floor(z);
        return tx < 0 || tz < 0 || tx >= _building.WidthTiles || tz >= _building.DepthTiles ? -1 : tz * _building.WidthTiles + tx;
    }

    /// <summary>
    /// Personal space: people slow down rather than walk through whoever is just ahead of them, so a
    /// crowded aisle moves slowly. Nobody ever stops dead, so two people can always get past each other.
    /// </summary>
    private double SpaceFactor(Customer c)
    {
        int here = CrowdIndex(c.X, c.Z), ahead = CrowdIndex(c.X + c.DirX * 0.8f, c.Z + c.DirZ * 0.8f);
        if (ahead < 0) return 1.0;
        int others = ahead == here ? _crowd[ahead] - 1 : _crowd[ahead];
        if (others >= 3 && !c.FeltCrowded && c.State == CustomerState.Shopping)
        {
            c.FeltCrowded = true;
            c.Satisfaction -= 4;
            Think(c, "It's so crowded I can hardly get down the aisle.");
        }

        return others <= 0 ? 1.0 : others == 1 ? 0.7 : others == 2 ? 0.5 : 0.35;
    }

    private WalkResult Walk(Customer c, double minutes)
    {
        float x = c.X, z = c.Z, dx = c.DirX, dz = c.DirZ;
        WalkResult r = NavWalk.Step(_nav, ref x, ref z, ref dx, ref dz, ref c.Field, ref c.FieldVersion, c.Target, c.Profile.Speed * minutes * SpaceFactor(c));
        c.X = x;
        c.Z = z;
        c.DirX = dx;
        c.DirZ = dz;
        return r;
    }

    private void Face(Customer c, int objectId)
    {
        if (!_building.Objects.TryGetValue(objectId, out PlacedObject? o)) return;
        CellRect r = _building.FootprintOf(o);
        float dx = (r.X + r.W * 0.5f) * GridConstants.CellSize - c.X, dz = (r.Z + r.D * 0.5f) * GridConstants.CellSize - c.Z;
        float d = MathF.Sqrt(dx * dx + dz * dz);
        if (d < 1e-3f) return;
        c.DirX = dx / d;
        c.DirZ = dz / d;
    }

    // ------------------------------------------------------------------------------------------------
    // Where to stand
    // ------------------------------------------------------------------------------------------------

    /// <summary>The point half a step out from the middle of an object's front (or back), and the outward direction.</summary>
    private (float X, float Z, float NormalX, float NormalZ) FrontPoint(PlacedObject o, bool back)
    {
        CellRect r = _building.FootprintOf(o);
        (int fx, int fz) = o.Rotation.Front();
        if (back) (fx, fz) = (-fx, -fz);
        const float cell = GridConstants.CellSize;
        float cx = (r.X + r.W * 0.5f) * cell, cz = (r.Z + r.D * 0.5f) * cell;
        float hx = r.W * cell * 0.5f, hz = r.D * cell * 0.5f;
        return (cx + fx * (hx + 0.25f), cz + fz * (hz + 0.25f), fx, fz);
    }

    /// <summary>The square a person stands on to use an object from the front or back. Null if it is blocked.</summary>
    public NavCell? AccessCell(int objectId, bool back)
    {
        if (_access.TryGetValue((objectId, back), out NavCell? cached)) return cached;
        NavCell? result = null;
        if (_building.Objects.TryGetValue(objectId, out PlacedObject? o))
        {
            (float x, float z, float nx, float nz) = FrontPoint(o, back);
            CellRect r = _building.FootprintOf(o);
            // Try the middle of the front first, then work outwards along it.
            float along = (nx != 0 ? r.D : r.W) * GridConstants.CellSize * 0.5f;
            for (float offset = 0; offset <= along && result is null; offset += NavCell.Size)
            {
                for (int side = 0; side < 2 && result is null; side++)
                {
                    // Nudged a hair off the grid line so a point on a boundary lands in a definite square.
                    float shift = (side == 0 ? offset : -offset) - 0.01f;
                    var cell = NavCell.At(nx != 0 ? x : x + shift, nz != 0 ? z : z + shift);
                    if (_nav.IsWalkable(cell)) result = cell;
                }
            }
        }

        _access[(objectId, back)] = result;
        return result;
    }
}
