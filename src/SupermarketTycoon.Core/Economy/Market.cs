using System;
using System.Collections.Generic;
using SupermarketTycoon.Core.Customers;
using SupermarketTycoon.Core.Products;
using SupermarketTycoon.Core.Stock;
using SupermarketTycoon.Core.Time;

namespace SupermarketTycoon.Core.Economy;

/// <summary>A wholesaler. All of them are invented.</summary>
/// <param name="Departments">Department ids supplied; empty means everything.</param>
/// <param name="PriceFactor">Their prices against the market price (1 = the market price).</param>
/// <param name="Reliability">Chance that a delivery turns up on time and complete.</param>
/// <param name="LeadDays">Days from order to delivery; 0 is the same day.</param>
/// <param name="Quality">Freshness of what they send: short-life food from a poor supplier has less life left.</param>
public sealed record SupplierDef(string Id, string Name, string Blurb, string[] Departments, double PriceFactor,
    long DeliveryFeePence, long MinimumOrderPence, double Reliability, int LeadDays, double Quality)
{
    /// <summary>Charged on a delivery worth less than the supplier's minimum order.</summary>
    public const long SmallOrderChargePence = 25_00;

    /// <summary>What a four-week contract costs to sign, and what it takes off the supplier's prices.</summary>
    public const long ContractFeePence = 200_00;
    public const double ContractDiscount = 0.06;
    public const int ContractDays = 28;

    /// <summary>Minutes a same-day supplier takes.</summary>
    public const int SameDayMinutes = 180;

    public bool Supplies(string departmentId) => Departments.Length == 0 || Array.IndexOf(Departments, departmentId) >= 0;

    public string LeadText => LeadDays switch { 0 => "Same day, 3 hours", 1 => "Next morning", _ => $"{LeadDays} days" };

    public static readonly IReadOnlyList<SupplierDef> All = new[]
    {
        new SupplierDef("harlow_finch", "Harlow & Finch Wholesale", "The dependable all-rounder. Everything, next morning.",
            Array.Empty<string>(), 1.00, 35_00, 250_00, 0.95, 1, 0.85),
        new SupplierDef("northgate", "Northgate Cash & Carry", "Dearer, but on your doorstep in three hours and no minimum order.",
            Array.Empty<string>(), 1.09, 15_00, 0, 0.98, 0, 0.80),
        new SupplierDef("penny_lane", "Penny Lane Value Supplies", "The cheapest prices in the trade. Slow, and not always all there.",
            Array.Empty<string>(), 0.85, 45_00, 500_00, 0.75, 3, 0.60),
        new SupplierDef("bulkline", "BulkLine Distribution", "Tins, packets, household and pet by the pallet. Big orders only.",
            new[] { "ambient_grocery", "tinned_food", "household", "pet", "biscuits_bakery", "crisps_snacks", "confectionery", "baby", "personal_care" },
            0.90, 60_00, 1_000_00, 0.90, 2, 0.85),
        new SupplierDef("meadowgate", "Meadowgate Dairies", "Milk, eggs, cheese and chilled meals, fresh every morning.",
            new[] { "dairy_eggs", "chilled_meals" }, 0.93, 20_00, 150_00, 0.96, 1, 0.97),
        new SupplierDef("orchard_vale", "Orchard Vale Produce", "Fruit and vegetables straight from the growers.",
            new[] { "fruit_veg" }, 0.92, 20_00, 100_00, 0.93, 1, 0.98),
        new SupplierDef("kingsbury", "Kingsbury Meat & Fish", "Butchery, fish and food to go from a family firm.",
            new[] { "fresh_meat", "fresh_fish", "food_to_go" }, 0.94, 25_00, 200_00, 0.94, 1, 0.96),
        new SupplierDef("polar_peak", "Polar Peak Frozen", "Frozen food specialists.",
            new[] { "frozen" }, 0.91, 30_00, 300_00, 0.94, 1, 0.90),
        new SupplierDef("brightwell", "Brightwell Drinks", "Soft drinks, beers, wines and spirits.",
            new[] { "soft_drinks", "alcohol" }, 0.92, 30_00, 400_00, 0.95, 2, 0.90),
    };
}

/// <summary>Something that can happen in the wider grocery trade.</summary>
/// <param name="Departments">Departments whose wholesale cost is affected; empty means all.</param>
/// <param name="Months">Months in which it can start; empty means any.</param>
public sealed record MarketEventDef(string Id, string Title, string Text, string[] Departments, double CostFactor,
    double DemandFactor, double FeeFactor, int DelayDays, int MinDays, int MaxDays, int[] Months)
{
    public static readonly IReadOnlyList<MarketEventDef> All = new[]
    {
        new MarketEventDef("dairy_shortage", "Dairy shortage", "Milk yields are down. Dairy and eggs cost a quarter more.",
            new[] { "dairy_eggs" }, 1.25, 1.0, 1.0, 0, 5, 9, Array.Empty<int>()),
        new MarketEventDef("poor_harvest", "Poor harvest", "A bad season in the fields. Fruit and vegetables cost a third more.",
            new[] { "fruit_veg" }, 1.32, 1.0, 1.0, 0, 10, 20, new[] { 7, 8, 9, 10 }),
        new MarketEventDef("fuel_crisis", "Fuel crisis", "Diesel is scarce. Delivery charges double and everything costs a little more.",
            Array.Empty<string>(), 1.04, 0.95, 2.0, 0, 5, 10, Array.Empty<int>()),
        new MarketEventDef("supplier_failure", "Supplier in trouble", "", Array.Empty<string>(), 1.0, 1.0, 1.0, 0, 14, 14, Array.Empty<int>()),
        new MarketEventDef("inflation", "Prices rising", "Inflation jumps. Wholesale prices rise 3% across the board, for good.",
            Array.Empty<string>(), 1.0, 1.0, 1.0, 0, 1, 1, Array.Empty<int>()),
        new MarketEventDef("extreme_weather", "Extreme weather", "Snow and ice. Fewer shoppers venture out and deliveries run a day late.",
            Array.Empty<string>(), 1.0, 0.6, 1.0, 1, 2, 3, new[] { 12, 1, 2 }),
        new MarketEventDef("christmas", "Christmas rush", "The busiest fortnight of the year. Shoppers come in droves.",
            new[] { "alcohol", "confectionery", "toys_seasonal" }, 1.05, 1.5, 1.0, 0, 15, 15, new[] { 12 }),
        new MarketEventDef("heatwave", "Heatwave", "A hot spell. More people are out shopping and drinks cost more to buy in.",
            new[] { "soft_drinks" }, 1.10, 1.15, 1.0, 0, 3, 6, new[] { 6, 7, 8 }),
        new MarketEventDef("product_recall", "Product recall", "", Array.Empty<string>(), 1.0, 1.0, 1.0, 0, 1, 1, Array.Empty<int>()),
        new MarketEventDef("strike", "Hauliers' strike", "Lorry drivers are on strike. Every delivery takes two days longer.",
            Array.Empty<string>(), 1.0, 1.0, 1.0, 2, 3, 5, Array.Empty<int>()),
    };

    public static MarketEventDef? Find(string id)
    {
        foreach (MarketEventDef d in All)
            if (d.Id == id) return d;
        return null;
    }
}

public sealed class ActiveEvent
{
    public required MarketEventDef Def { get; init; }
    public required int StartDay { get; init; }

    /// <summary>The last day on which the event applies.</summary>
    public required int EndDay { get; init; }
}

/// <summary>A rival store competing for the same shoppers. All of them are invented.</summary>
public sealed class Competitor
{
    public required string Name { get; init; }
    public required string Blurb { get; init; }

    /// <summary>Their usual prices against recommended prices (1 = recommended price).</summary>
    public required double BasePriceIndex { get; init; }
    public required double Quality { get; init; }

    /// <summary>How big a draw they are locally.</summary>
    public required double Pull { get; init; }
    public double PriceIndex { get; internal set; }

    /// <summary>Last day of a price-cutting campaign, or -1.</summary>
    public int CampaignUntilDay { get; internal set; } = -1;
}

public enum DeliveryStatus
{
    Ordered,
    Arrived,
    Cancelled,
}

public sealed class DeliveryLine
{
    public int Product { get; init; }
    public int Cases { get; set; }
    public long PaidPence { get; set; }
}

/// <summary>One lorry load from one supplier.</summary>
public sealed class Delivery
{
    public required int Id { get; init; }
    public required int Supplier { get; init; }
    public required int OrderedDay { get; init; }
    public required double OrderedAt { get; init; }

    /// <summary>When it is due, in minutes since the game began.</summary>
    public double DueAt { get; internal set; }
    public long FeePence { get; internal set; }
    public bool Late { get; internal set; }
    public bool Short { get; internal set; }
    public bool SmallOrder { get; internal set; }
    public DeliveryStatus Status { get; internal set; }
    public double ArrivedAt { get; internal set; }
    public List<DeliveryLine> Lines { get; } = new();

    public long GoodsPence
    {
        get
        {
            long sum = 0;
            foreach (DeliveryLine l in Lines) sum += l.PaidPence;
            return sum;
        }
    }

    public int Cases
    {
        get
        {
            int n = 0;
            foreach (DeliveryLine l in Lines) n += l.Cases;
            return n;
        }
    }
}

public sealed record NewsItem(int Day, string Text, bool Bad);

/// <summary>Everything the market needs written to a save, in plain types with stable ids.</summary>
public sealed class MarketSnapshot
{
    public bool Instant { get; set; }
    public double Inflation { get; set; } = 1;
    public Dictionary<string, double> Index { get; set; } = new();
    public Dictionary<string, string> Preferred { get; set; } = new();
    public Dictionary<string, int> Contracts { get; set; } = new();
    public Dictionary<string, int> Closed { get; set; } = new();
    public List<EventSnapshot> Events { get; set; } = new();
    public List<CompetitorSnapshot> Competitors { get; set; } = new();
    public List<DeliverySnapshot> Deliveries { get; set; } = new();
    public List<NewsSnapshot> News { get; set; } = new();
    public int NextDeliveryId { get; set; } = 1;

    public sealed class EventSnapshot
    {
        public string Id { get; set; } = "";
        public int Start { get; set; }
        public int End { get; set; }
    }

    public sealed class CompetitorSnapshot
    {
        public string Name { get; set; } = "";
        public double Price { get; set; }
        public int Campaign { get; set; } = -1;
    }

    public sealed class DeliverySnapshot
    {
        public int Id { get; set; }
        public string Supplier { get; set; } = "";
        public int Day { get; set; }
        public double At { get; set; }
        public double Due { get; set; }
        public long Fee { get; set; }
        public bool Late { get; set; }
        public bool Short { get; set; }
        public bool Small { get; set; }
        public int Status { get; set; }
        public double Arrived { get; set; }
        public List<LineSnapshot> Lines { get; set; } = new();
    }

    public sealed class LineSnapshot
    {
        public string P { get; set; } = "";
        public int C { get; set; }
        public long Paid { get; set; }
    }

    public sealed class NewsSnapshot
    {
        public int Day { get; set; }
        public string Text { get; set; } = "";
        public bool Bad { get; set; }
    }
}

/// <summary>
/// The world outside the store: what things cost to buy in, who delivers them and when, what is going on
/// in the trade, and the competitors down the road.
/// </summary>
public sealed class MarketSystem
{
    /// <summary>Chance each morning that something new happens in the trade.</summary>
    public const double DailyEventChance = 0.07;

    /// <summary>Minutes the lorry stays at the delivery point.</summary>
    public const double LorryMinutes = 45;

    private readonly ProductCatalog _catalog;
    private readonly StoreStock _stock;
    private readonly Finance _finance;
    private readonly GameClock _clock;
    private readonly CustomerSystem _customers;
    private readonly Random _rng;
    private readonly double[] _index;
    private readonly int[] _preferred;
    private readonly int[] _contractUntil;
    private readonly int[] _closedUntil;
    private readonly List<ActiveEvent> _events = new();
    private readonly List<Competitor> _competitors = new();
    private readonly List<Delivery> _deliveries = new();
    private readonly List<NewsItem> _news = new();
    private int _nextDeliveryId = 1;
    private double _demandTimer;
    private bool _instant;

    public MarketSystem(ProductCatalog catalog, StoreStock stock, Finance finance, GameClock clock, CustomerSystem customers, int seed)
    {
        _catalog = catalog;
        _stock = stock;
        _finance = finance;
        _clock = clock;
        _customers = customers;
        _rng = new Random(seed ^ 0x4D4B);
        _index = new double[catalog.Departments.Count];
        _preferred = new int[catalog.Departments.Count];
        Array.Fill(_index, 1.0);
        _contractUntil = new int[SupplierDef.All.Count];
        _closedUntil = new int[SupplierDef.All.Count];
        Array.Fill(_contractUntil, -1);
        Array.Fill(_closedUntil, -1);
        _competitors.Add(new Competitor { Name = "ValueMart", Blurb = "A big discount supermarket on the retail park.", BasePriceIndex = 0.92, Quality = 0.50, Pull = 1.0 });
        _competitors.Add(new Competitor { Name = "FreshCo", Blurb = "A mid-market supermarket known for its fresh food.", BasePriceIndex = 1.00, Quality = 0.75, Pull = 0.9 });
        _competitors.Add(new Competitor { Name = "MarketPlus", Blurb = "A convenience chain with a shop on every corner.", BasePriceIndex = 1.06, Quality = 0.60, Pull = 0.7 });
        _competitors.Add(new Competitor { Name = "Budget Foods", Blurb = "No frills, cardboard boxes and the lowest prices in town.", BasePriceIndex = 0.86, Quality = 0.35, Pull = 0.6 });
        _competitors.Add(new Competitor { Name = "Premium Grocers", Blurb = "An upmarket food hall for those who do not look at the price.", BasePriceIndex = 1.20, Quality = 0.95, Pull = 0.4 });
        foreach (Competitor c in _competitors) c.PriceIndex = c.BasePriceIndex;
        _stock.OrderRoute = OnOrder;
        StartSeasonalEvents(clock.Day);
        RefreshCosts();
        RefreshDemand();
    }

    public IReadOnlyList<SupplierDef> Suppliers => SupplierDef.All;
    public IReadOnlyList<ActiveEvent> Events => _events;
    public IReadOnlyList<Competitor> Competitors => _competitors;
    public IReadOnlyList<Delivery> Deliveries => _deliveries;
    public IReadOnlyList<NewsItem> News => _news;

    /// <summary>Cumulative inflation since the game began (1 = none).</summary>
    public double Inflation { get; private set; } = 1.0;

    /// <summary>Until this moment (minutes since the game began) a lorry is at the delivery point.</summary>
    public double LorryUntil { get; private set; } = -1;

    public bool LorryPresent => _clock.TotalMinutes < LorryUntil;

    /// <summary>The store's share of local grocery shoppers, 0 to 1.</summary>
    public double MarketShare { get; private set; }

    /// <summary>The store's prices against recommended prices across everything on its shelves (1 = recommended).</summary>
    public double PlayerPriceIndex { get; private set; } = 1.0;

    /// <summary>Footfall from outside the market itself: advertising, loyalty and the calendar.</summary>
    public Func<double>? ExternalDemand { get; set; }

    /// <summary>Raised when a delivery is unloaded at the store.</summary>
    public event Action<Delivery>? DeliveryArrived;

    /// <summary>Raised when there is something new to read.</summary>
    public event Action<NewsItem>? NewsAdded;

    /// <summary>Raised when suppliers, deliveries, events or prices change.</summary>
    public event Action? Changed;

    /// <summary>Sandbox option: stock ordered arrives in the warehouse at once, with no lorry and no delivery charge.</summary>
    public bool InstantDeliveries
    {
        get => _instant;
        set
        {
            _instant = value;
            _stock.OrderRoute = value ? null : OnOrder;
        }
    }

    // ------------------------------------------------------------------------------------------------
    // Prices
    // ------------------------------------------------------------------------------------------------

    /// <summary>Today's market price level for a department before any supplier's terms (1 = the catalogue cost).</summary>
    public double PriceLevel(int department) => _index[department] * Inflation * EventCostFactor(department);

    public double EventCostFactor(int department)
    {
        string id = _catalog.Departments[department].Id;
        double f = 1.0;
        foreach (ActiveEvent e in _events)
            if (e.Def.CostFactor != 1.0 && (e.Def.Departments.Length == 0 || Array.IndexOf(e.Def.Departments, id) >= 0)) f *= e.Def.CostFactor;
        return f;
    }

    private double EventDemandFactor()
    {
        double f = 1.0;
        foreach (ActiveEvent e in _events) f *= e.Def.DemandFactor;
        return f;
    }

    private double EventFeeFactor()
    {
        double f = 1.0;
        foreach (ActiveEvent e in _events) f *= e.Def.FeeFactor;
        return f;
    }

    private int EventDelayDays()
    {
        int d = 0;
        foreach (ActiveEvent e in _events) d += e.Def.DelayDays;
        return d;
    }

    public bool HasContract(int supplier) => _contractUntil[supplier] >= _clock.Day;
    public int ContractUntilDay(int supplier) => _contractUntil[supplier];
    public bool IsClosed(int supplier) => _closedUntil[supplier] >= _clock.Day;

    /// <summary>The last day of a supplier's contract, or of its closure.</summary>
    public int ContractOrClosedUntil(int supplier, bool closed) => closed ? _closedUntil[supplier] : _contractUntil[supplier];

    /// <summary>What a supplier charges against the market price today, contract included.</summary>
    public double SupplierFactor(int supplier) => SupplierDef.All[supplier].PriceFactor * (HasContract(supplier) ? 1.0 - SupplierDef.ContractDiscount : 1.0);

    /// <summary>What one unit of a product costs from a given supplier today.</summary>
    public long CostFrom(int product, int supplier)
    {
        ProductDef p = _catalog[product];
        return Math.Max(1, (long)Math.Round(p.BaseCostPence * PriceLevel(p.Department) * SupplierFactor(supplier)));
    }

    /// <summary>The supplier chosen for a department.</summary>
    public int PreferredSupplier(int department) => _preferred[department];

    /// <summary>The supplier an order placed now would go to: the chosen one, or the general wholesaler if they cannot trade.</summary>
    public int EffectiveSupplier(int department) => IsClosed(_preferred[department]) ? 0 : _preferred[department];

    public bool CanSupply(int supplier, int department) => SupplierDef.All[supplier].Supplies(_catalog.Departments[department].Id);

    public bool SetPreferredSupplier(int department, int supplier)
    {
        if (supplier < 0 || supplier >= SupplierDef.All.Count || !CanSupply(supplier, department) || IsClosed(supplier)) return false;
        _preferred[department] = supplier;
        RefreshCosts();
        return true;
    }

    /// <summary>Signs a four-week contract for a discount on everything the supplier sells.</summary>
    public bool SignContract(int supplier)
    {
        if (HasContract(supplier) || IsClosed(supplier)) return false;
        if (!_finance.TrySpend(LedgerCategory.Other, SupplierDef.ContractFeePence)) return false;
        _contractUntil[supplier] = _clock.Day + SupplierDef.ContractDays - 1;
        AddNews($"Signed a four-week contract with {SupplierDef.All[supplier].Name}: {SupplierDef.ContractDiscount * 100:0}% off their prices.", false);
        RefreshCosts();
        return true;
    }

    /// <summary>Sets every product's cost to today's price from the supplier its department uses.</summary>
    public void RefreshCosts()
    {
        for (int i = 0; i < _catalog.Count; i++) _stock.SetCostPrice(i, CostFrom(i, EffectiveSupplier(_catalog[i].Department)));
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------------------------------------
    // Orders and deliveries
    // ------------------------------------------------------------------------------------------------

    /// <summary>The delivery an order to this supplier would join now, if one is still open.</summary>
    public Delivery? OpenDelivery(int supplier)
    {
        SupplierDef def = SupplierDef.All[supplier];
        foreach (Delivery d in _deliveries)
        {
            if (d.Status != DeliveryStatus.Ordered || d.Supplier != supplier) continue;
            if (def.LeadDays == 0 ? _clock.TotalMinutes - d.OrderedAt <= 30 : d.OrderedDay == _clock.Day) return d;
        }

        return null;
    }

    /// <summary>What the next delivery from a supplier would cost in carriage.</summary>
    public long DeliveryFee(int supplier) => (long)Math.Round(SupplierDef.All[supplier].DeliveryFeePence * EventFeeFactor());

    private void OnOrder(int product, int cases, long paid)
    {
        int supplier = EffectiveSupplier(_catalog[product].Department);
        SupplierDef def = SupplierDef.All[supplier];
        Delivery? delivery = OpenDelivery(supplier);
        if (delivery is null)
        {
            double now = _clock.TotalMinutes;
            double due;
            if (def.LeadDays == 0)
            {
                due = now + SupplierDef.SameDayMinutes;
                // Nothing is delivered late in the evening: it comes first thing instead.
                if (due % GameClock.MinutesPerDay > 20 * 60 || due % GameClock.MinutesPerDay < 6 * 60)
                    due = (Math.Floor(now / GameClock.MinutesPerDay) + 1) * GameClock.MinutesPerDay + 7 * 60;
                due += EventDelayDays() * GameClock.MinutesPerDay;
            }
            else
            {
                due = (_clock.Day + def.LeadDays + EventDelayDays()) * (double)GameClock.MinutesPerDay + 6 * 60 + 30 + _rng.Next(0, 120);
            }

            delivery = new Delivery
            {
                Id = _nextDeliveryId++, Supplier = supplier, OrderedDay = _clock.Day, OrderedAt = now, DueAt = due,
                FeePence = DeliveryFee(supplier), Status = DeliveryStatus.Ordered,
            };
            _finance.Spend(LedgerCategory.DeliveryCharges, delivery.FeePence);
            _deliveries.Add(delivery);
        }

        DeliveryLine? line = delivery.Lines.Find(l => l.Product == product);
        if (line is null) delivery.Lines.Add(new DeliveryLine { Product = product, Cases = cases, PaidPence = paid });
        else
        {
            line.Cases += cases;
            line.PaidPence += paid;
        }

        Changed?.Invoke();
    }

    /// <summary>Called every simulation step: lorries arrive when they are due.</summary>
    public void Update(double minutes)
    {
        double now = _clock.TotalMinutes;
        for (int i = 0; i < _deliveries.Count; i++)
        {
            Delivery d = _deliveries[i];
            if (d.Status == DeliveryStatus.Ordered && now >= d.DueAt) Arrive(d);
        }

        _demandTimer -= minutes;
        if (_demandTimer <= 0)
        {
            _demandTimer = 60;
            RefreshDemand();
        }
    }

    private void Arrive(Delivery d)
    {
        SupplierDef def = SupplierDef.All[d.Supplier];
        if (!d.Late && _rng.NextDouble() > def.Reliability)
        {
            if (_rng.Next(2) == 0)
            {
                d.Late = true;
                d.DueAt += GameClock.MinutesPerDay;
                AddNews($"The delivery from {def.Name} is running a day late.", true);
                Changed?.Invoke();
                return;
            }

            long refund = 0;
            foreach (DeliveryLine line in d.Lines)
            {
                int missing = (int)Math.Ceiling(line.Cases * 0.3);
                if (line.Cases <= 1 || missing <= 0) continue;
                long back = line.PaidPence * missing / line.Cases;
                _stock.CancelOnOrder(line.Product, missing * _catalog[line.Product].CaseSize);
                line.Cases -= missing;
                line.PaidPence -= back;
                refund += back;
            }

            if (refund > 0)
            {
                d.Short = true;
                _finance.Refund(LedgerCategory.StockPurchases, refund);
                AddNews($"{def.Name} delivered short. {Finance.Format(refund)} has been refunded.", true);
            }
        }

        if (d.GoodsPence < def.MinimumOrderPence)
        {
            d.SmallOrder = true;
            _finance.Spend(LedgerCategory.DeliveryCharges, SupplierDef.SmallOrderChargePence);
        }

        foreach (DeliveryLine line in d.Lines)
        {
            ProductDef p = _catalog[line.Product];
            double freshness = p.ShelfLifeDays <= 30 ? 0.6 + 0.4 * def.Quality : 1.0;
            int life = Math.Max(1, (int)Math.Round(p.ShelfLifeDays * freshness));
            _stock.ArriveGoodsIn(line.Product, line.Cases * p.CaseSize, _clock.Day + life);
        }

        d.Status = DeliveryStatus.Arrived;
        d.ArrivedAt = _clock.TotalMinutes;
        LorryUntil = d.ArrivedAt + LorryMinutes;
        DeliveryArrived?.Invoke(d);
        Changed?.Invoke();
    }

    private void Cancel(Delivery d, string why)
    {
        long refund = d.FeePence;
        foreach (DeliveryLine line in d.Lines)
        {
            _stock.CancelOnOrder(line.Product, line.Cases * _catalog[line.Product].CaseSize);
            refund += line.PaidPence;
        }

        _finance.Refund(LedgerCategory.StockPurchases, refund - d.FeePence);
        _finance.Refund(LedgerCategory.DeliveryCharges, d.FeePence);
        d.Status = DeliveryStatus.Cancelled;
        AddNews($"{why} {Finance.Format(refund)} has been refunded.", true);
    }

    // ------------------------------------------------------------------------------------------------
    // The daily step
    // ------------------------------------------------------------------------------------------------

    internal void StartDay(int day)
    {
        // Wholesale prices wander and drift back towards normal.
        for (int i = 0; i < _index.Length; i++)
        {
            double step = (1.0 - _index[i]) * 0.08 + (_rng.NextDouble() - 0.5) * 0.03;
            _index[i] = Math.Clamp(_index[i] + step, 0.8, 1.3);
        }

        Inflation *= 1.00008;

        _events.RemoveAll(e => e.EndDay < day);
        for (int s = 0; s < _closedUntil.Length; s++)
        {
            if (_closedUntil[s] == day - 1) AddNews($"{SupplierDef.All[s].Name} is trading again.", false);
            if (_contractUntil[s] == day - 1) AddNews($"The contract with {SupplierDef.All[s].Name} has run out.", false);
        }

        StartSeasonalEvents(day);
        if (_rng.NextDouble() < DailyEventChance) StartRandomEvent(day);

        foreach (Competitor c in _competitors)
        {
            if (c.CampaignUntilDay >= 0 && c.CampaignUntilDay < day) c.CampaignUntilDay = -1;
            if (c.CampaignUntilDay < 0 && _rng.NextDouble() < 0.03)
            {
                c.CampaignUntilDay = day + 6;
                AddNews($"{c.Name} has launched a week of price cuts.", true);
            }

            double target = c.BasePriceIndex * (c.CampaignUntilDay >= 0 ? 0.93 : 1.0);
            c.PriceIndex = Math.Clamp(c.PriceIndex + (target - c.PriceIndex) * 0.5 + (_rng.NextDouble() - 0.5) * 0.01, 0.7, 1.4);
        }

        // Old paperwork is thrown away.
        _deliveries.RemoveAll(d => d.Status != DeliveryStatus.Ordered && d.OrderedDay < day - 7);
        RefreshCosts();
        RefreshDemand();
    }

    private void StartSeasonalEvents(int day)
    {
        DateOnly date = GameClock.StartDate.AddDays(day);
        if (date.Month == 12 && date.Day >= 10 && date.Day <= 24 && !IsActive("christmas"))
        {
            MarketEventDef def = MarketEventDef.Find("christmas")!;
            _events.Add(new ActiveEvent { Def = def, StartDay = day, EndDay = day + (24 - date.Day) });
            AddNews($"{def.Title}. {def.Text}", false);
        }
    }

    public bool IsActive(string eventId)
    {
        foreach (ActiveEvent e in _events)
            if (e.Def.Id == eventId) return true;
        return false;
    }

    private void StartRandomEvent(int day)
    {
        int month = GameClock.StartDate.AddDays(day).Month;
        var candidates = new List<MarketEventDef>();
        foreach (MarketEventDef def in MarketEventDef.All)
        {
            if (def.Id == "christmas" || IsActive(def.Id)) continue;
            if (def.Months.Length > 0 && Array.IndexOf(def.Months, month) < 0) continue;
            candidates.Add(def);
        }

        if (candidates.Count > 0) StartEvent(candidates[_rng.Next(candidates.Count)].Id, day);
    }

    /// <summary>Starts an event now. Returns false if it cannot happen (already running, or nothing for it to act on).</summary>
    public bool StartEvent(string eventId, int day)
    {
        MarketEventDef? def = MarketEventDef.Find(eventId);
        if (def is null || IsActive(eventId)) return false;
        int length = def.MinDays + _rng.Next(def.MaxDays - def.MinDays + 1);
        switch (def.Id)
        {
            case "supplier_failure":
            {
                // Only a specialist fails: the general wholesalers are always there to fall back on.
                var open = new List<int>();
                for (int s = 3; s < SupplierDef.All.Count; s++)
                    if (!IsClosed(s)) open.Add(s);
                if (open.Count == 0) return false;
                int failed = open[_rng.Next(open.Count)];
                _closedUntil[failed] = day + length - 1;
                _contractUntil[failed] = -1;
                AddNews($"{SupplierDef.All[failed].Name} has gone into administration and cannot deliver for two weeks. Orders go to {SupplierDef.All[0].Name} meanwhile.", true);
                foreach (Delivery d in _deliveries)
                    if (d.Status == DeliveryStatus.Ordered && d.Supplier == failed) Cancel(d, $"The delivery from {SupplierDef.All[failed].Name} will not come.");
                break;
            }

            case "inflation":
                Inflation *= 1.03;
                AddNews($"{def.Title}. {def.Text}", true);
                break;

            case "product_recall":
            {
                var stocked = new List<int>();
                for (int i = 0; i < _catalog.Count; i++)
                    if (_stock.ShelfUnits(i) + _stock.WarehouseUnits(i) > 0) stocked.Add(i);
                if (stocked.Count == 0) return false;
                int product = stocked[_rng.Next(stocked.Count)];
                long cost = _stock.CostPrice(product);
                int units = _stock.RemoveAllOf(product);
                _finance.Refund(LedgerCategory.StockPurchases, units * cost);
                AddNews($"Product recall: {_catalog[product].Name} has been withdrawn. {units} units were sent back and {Finance.Format(units * cost)} refunded.", true);
                break;
            }

            default:
                AddNews($"{def.Title}. {def.Text}", def.CostFactor > 1 || def.DemandFactor < 1 || def.FeeFactor > 1 || def.DelayDays > 0);
                break;
        }

        _events.Add(new ActiveEvent { Def = def, StartDay = day, EndDay = day + length - 1 });
        RefreshCosts();
        RefreshDemand();
        return true;
    }

    // ------------------------------------------------------------------------------------------------
    // Competition
    // ------------------------------------------------------------------------------------------------

    private static double Attraction(double quality, double priceIndex) => (0.4 + quality) / Math.Pow(Math.Max(0.5, priceIndex), 3);

    /// <summary>Works out the store's price level, its share of local shoppers and the footfall that follows.</summary>
    public void RefreshDemand()
    {
        double retail = 0, recommended = 0;
        for (int i = 0; i < _catalog.Count; i++)
        {
            if (!_stock.IsRanged(i)) continue;
            retail += _stock.RetailPrice(i);
            recommended += _catalog[i].RrpPence;
        }

        PlayerPriceIndex = recommended > 0 ? retail / recommended : 1.0;
        double rivals = 0, rivalsUsual = 0;
        foreach (Competitor c in _competitors)
        {
            rivals += c.Pull * Attraction(c.Quality, c.PriceIndex);
            rivalsUsual += c.Pull * Attraction(c.Quality, c.BasePriceIndex);
        }

        double mine = Attraction(_customers.Reputation / 100.0, PlayerPriceIndex);
        MarketShare = mine / (mine + rivals);
        // Reputation already drives arrivals, so only price is compared here.
        double priced = Attraction(0.5, PlayerPriceIndex), usual = Attraction(0.5, 1.0);
        double competition = Math.Pow(priced / (priced + rivals) / (usual / (usual + rivalsUsual)), 0.6);
        _customers.DemandFactor = Math.Clamp(competition, 0.6, 1.5) * EventDemandFactor() * (ExternalDemand?.Invoke() ?? 1.0);
    }

    private void AddNews(string text, bool bad)
    {
        var item = new NewsItem(_clock.Day, text, bad);
        _news.Add(item);
        if (_news.Count > 60) _news.RemoveAt(0);
        NewsAdded?.Invoke(item);
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------------------------------------
    // Saving
    // ------------------------------------------------------------------------------------------------

    public MarketSnapshot Snapshot()
    {
        var s = new MarketSnapshot { Instant = _instant, Inflation = Inflation, NextDeliveryId = _nextDeliveryId };
        for (int i = 0; i < _index.Length; i++)
        {
            string id = _catalog.Departments[i].Id;
            s.Index[id] = _index[i];
            s.Preferred[id] = SupplierDef.All[_preferred[i]].Id;
        }

        for (int i = 0; i < SupplierDef.All.Count; i++)
        {
            if (_contractUntil[i] >= 0) s.Contracts[SupplierDef.All[i].Id] = _contractUntil[i];
            if (_closedUntil[i] >= 0) s.Closed[SupplierDef.All[i].Id] = _closedUntil[i];
        }

        foreach (ActiveEvent e in _events) s.Events.Add(new MarketSnapshot.EventSnapshot { Id = e.Def.Id, Start = e.StartDay, End = e.EndDay });
        foreach (Competitor c in _competitors) s.Competitors.Add(new MarketSnapshot.CompetitorSnapshot { Name = c.Name, Price = c.PriceIndex, Campaign = c.CampaignUntilDay });
        foreach (Delivery d in _deliveries)
        {
            var ds = new MarketSnapshot.DeliverySnapshot
            {
                Id = d.Id, Supplier = SupplierDef.All[d.Supplier].Id, Day = d.OrderedDay, At = d.OrderedAt, Due = d.DueAt, Fee = d.FeePence,
                Late = d.Late, Short = d.Short, Small = d.SmallOrder, Status = (int)d.Status, Arrived = d.ArrivedAt,
            };
            foreach (DeliveryLine l in d.Lines) ds.Lines.Add(new MarketSnapshot.LineSnapshot { P = _catalog[l.Product].Id, C = l.Cases, Paid = l.PaidPence });
            s.Deliveries.Add(ds);
        }

        int from = Math.Max(0, _news.Count - 30);
        for (int i = from; i < _news.Count; i++) s.News.Add(new MarketSnapshot.NewsSnapshot { Day = _news[i].Day, Text = _news[i].Text, Bad = _news[i].Bad });
        return s;
    }

    public void Restore(MarketSnapshot s)
    {
        Inflation = s.Inflation <= 0 ? 1 : s.Inflation;
        _nextDeliveryId = Math.Max(1, s.NextDeliveryId);
        for (int i = 0; i < _index.Length; i++)
        {
            string id = _catalog.Departments[i].Id;
            if (s.Index.TryGetValue(id, out double v)) _index[i] = v;
            if (s.Preferred.TryGetValue(id, out string? supplier))
            {
                int index = SupplierIndex(supplier);
                if (index >= 0 && CanSupply(index, i)) _preferred[i] = index;
            }
        }

        foreach ((string id, int until) in s.Contracts)
            if (SupplierIndex(id) is >= 0 and var i) _contractUntil[i] = until;
        foreach ((string id, int until) in s.Closed)
            if (SupplierIndex(id) is >= 0 and var i) _closedUntil[i] = until;
        _events.Clear();
        foreach (MarketSnapshot.EventSnapshot e in s.Events)
            if (MarketEventDef.Find(e.Id) is { } def) _events.Add(new ActiveEvent { Def = def, StartDay = e.Start, EndDay = e.End });
        foreach (MarketSnapshot.CompetitorSnapshot c in s.Competitors)
        {
            Competitor? mine = _competitors.Find(x => x.Name == c.Name);
            if (mine is null) continue;
            mine.PriceIndex = c.Price;
            mine.CampaignUntilDay = c.Campaign;
        }

        _deliveries.Clear();
        var onOrder = new int[_catalog.Count];
        foreach (MarketSnapshot.DeliverySnapshot ds in s.Deliveries)
        {
            int supplier = SupplierIndex(ds.Supplier);
            if (supplier < 0) continue;
            var d = new Delivery
            {
                Id = ds.Id, Supplier = supplier, OrderedDay = ds.Day, OrderedAt = ds.At, DueAt = ds.Due, FeePence = ds.Fee,
                Late = ds.Late, Short = ds.Short, SmallOrder = ds.Small, Status = (DeliveryStatus)ds.Status, ArrivedAt = ds.Arrived,
            };
            foreach (MarketSnapshot.LineSnapshot l in ds.Lines)
            {
                if (!_catalog.TryGetIndex(l.P, out int product)) continue;
                d.Lines.Add(new DeliveryLine { Product = product, Cases = l.C, PaidPence = l.Paid });
                if (d.Status == DeliveryStatus.Ordered) onOrder[product] += l.C * _catalog[product].CaseSize;
            }

            _deliveries.Add(d);
        }

        for (int i = 0; i < onOrder.Length; i++) _stock.RestoreOnOrder(i, onOrder[i]);
        _news.Clear();
        foreach (MarketSnapshot.NewsSnapshot n in s.News) _news.Add(new NewsItem(n.Day, n.Text, n.Bad));
        InstantDeliveries = s.Instant;
        RefreshCosts();
        RefreshDemand();
    }

    /// <summary>Carries the market over to a replacement simulation (a larger plot).</summary>
    internal void Adopt(MarketSystem previous)
    {
        MarketSnapshot s = previous.Snapshot();
        Restore(s);
        _news.Clear();
        _news.AddRange(previous._news);
        LorryUntil = previous.LorryUntil;
    }

    private static int SupplierIndex(string id)
    {
        for (int i = 0; i < SupplierDef.All.Count; i++)
            if (SupplierDef.All[i].Id == id) return i;
        return -1;
    }
}
