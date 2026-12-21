using System;
using System.Collections.Generic;
using SupermarketTycoon.Core.Customers;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Products;
using SupermarketTycoon.Core.Stock;
using SupermarketTycoon.Core.Time;

namespace SupermarketTycoon.Core.Operations;

public enum OnlineOrderStatus
{
    Waiting,
    Picking,
    OutForDelivery,
    Delivered,
    Missed,
}

/// <summary>One order placed online for delivery to somebody's home.</summary>
public sealed class OnlineOrder
{
    public required int Id { get; init; }

    /// <summary>When it was placed, in minutes since the game began.</summary>
    public required double PlacedAt { get; init; }

    /// <summary>What was asked for: product and quantity.</summary>
    public required List<(int Product, int Qty)> Lines { get; init; }

    /// <summary>What the driver found on the shelves, at the price on the day.</summary>
    public List<BasketLine> Picked { get; } = new();

    public OnlineOrderStatus Status { get; internal set; }
    public int DriverId { get; internal set; }

    public int UnitsWanted
    {
        get
        {
            int n = 0;
            foreach ((int _, int qty) in Lines) n += qty;
            return n;
        }
    }

    public int UnitsPicked
    {
        get
        {
            int n = 0;
            foreach (BasketLine l in Picked) n += l.Qty;
            return n;
        }
    }

    public long ValuePence
    {
        get
        {
            long v = 0;
            foreach (BasketLine l in Picked) v += l.Qty * l.PricePence;
            return v;
        }
    }
}

/// <summary>
/// Home delivery. While it is switched on, people order online through the day. A delivery driver picks
/// each order from the shop's own shelves, takes it out on a round and the money comes in when it is
/// delivered. Orders nobody gets to by midnight are missed and cost a little reputation.
/// </summary>
public sealed class HomeDeliverySystem
{
    public const long DeliveryFeePence = 3_50;
    public const double RoundMinutes = 40;
    public const int MaxWaiting = 10;
    public const double OrdersPerHour = 1.5;
    private const int HistoryLength = 40;

    private readonly StoreStock _stock;
    private readonly Finance _finance;
    private readonly GameClock _clock;
    private readonly CustomerSystem _customers;
    private readonly ProductCatalog _catalog;
    private readonly Random _rng;
    private readonly List<OnlineOrder> _orders = new();
    private readonly List<int> _available = new();
    private double _next = -1;
    private int _nextId = 1;

    public HomeDeliverySystem(StoreStock stock, Finance finance, GameClock clock, CustomerSystem customers, int seed)
    {
        _stock = stock;
        _finance = finance;
        _clock = clock;
        _customers = customers;
        _catalog = stock.Catalog;
        _rng = new Random(seed ^ 0x51ed);
    }

    /// <summary>Whether the store is taking online orders.</summary>
    public bool Enabled { get; set; }

    /// <summary>Recent orders, oldest first.</summary>
    public IReadOnlyList<OnlineOrder> Orders => _orders;

    public int DeliveredToday { get; private set; }
    public int MissedToday { get; private set; }
    public long TakingsTodayPence { get; private set; }
    public int DeliveredEver { get; internal set; }

    /// <summary>Raised when an order arrives, is delivered or is missed.</summary>
    public event Action<OnlineOrder>? OrderChanged;

    public int WaitingCount
    {
        get
        {
            int n = 0;
            foreach (OnlineOrder o in _orders)
                if (o.Status == OnlineOrderStatus.Waiting) n++;
            return n;
        }
    }

    public void Update(double minutes)
    {
        if (!Enabled || !_customers.IsOpenNow)
        {
            _next = -1;
            return;
        }

        double perMinute = OrdersPerHour / 60.0 * _customers.DemandFactor * Math.Clamp(_customers.Reputation / 50.0, 0.3, 2.0);
        if (_next < 0) _next = -Math.Log(1.0 - _rng.NextDouble()) / perMinute;
        _next -= minutes;
        if (_next > 0) return;
        _next = -Math.Log(1.0 - _rng.NextDouble()) / perMinute;
        if (WaitingCount < MaxWaiting) PlaceOrder();
    }

    /// <summary>Somebody orders three to six things the store has on its shelves. Null if the shelves are bare.</summary>
    public OnlineOrder? PlaceOrder()
    {
        _available.Clear();
        for (int i = 0; i < _catalog.Count; i++)
            if (_stock.IsRanged(i) && _stock.ShelfUnits(i) > 0) _available.Add(i);
        if (_available.Count == 0) return null;
        int wanted = Math.Min(_available.Count, 3 + _rng.Next(4));
        var lines = new List<(int, int)>();
        for (int i = 0; i < wanted; i++)
        {
            int at = _rng.Next(_available.Count);
            lines.Add((_available[at], 1 + _rng.Next(3)));
            _available.RemoveAt(at);
        }

        var order = new OnlineOrder { Id = _nextId++, PlacedAt = _clock.TotalMinutes, Lines = lines };
        _orders.Add(order);
        while (_orders.Count > HistoryLength && _orders[0].Status is OnlineOrderStatus.Delivered or OnlineOrderStatus.Missed) _orders.RemoveAt(0);
        OrderChanged?.Invoke(order);
        return order;
    }

    /// <summary>The oldest order nobody has started, now the driver's.</summary>
    internal OnlineOrder? TakeNext(int driverId)
    {
        foreach (OnlineOrder o in _orders)
        {
            if (o.Status != OnlineOrderStatus.Waiting) continue;
            o.Status = OnlineOrderStatus.Picking;
            o.DriverId = driverId;
            return o;
        }

        return null;
    }

    internal void AddPicked(OnlineOrder order, int product, int qty)
    {
        if (qty > 0) order.Picked.Add(new BasketLine(product, qty, _stock.SellingPrice(product, false)));
    }

    /// <summary>The order leaves the store, or is given up if nothing on it could be found.</summary>
    internal bool Dispatch(OnlineOrder order)
    {
        if (order.Picked.Count == 0)
        {
            Miss(order);
            return false;
        }

        order.Status = OnlineOrderStatus.OutForDelivery;
        return true;
    }

    /// <summary>Delivered: the goods and the delivery charge are paid for.</summary>
    internal void Complete(OnlineOrder order)
    {
        if (order.Status != OnlineOrderStatus.OutForDelivery) return;
        order.Status = OnlineOrderStatus.Delivered;
        long value = order.ValuePence;
        _finance.Earn(LedgerCategory.Sales, value);
        _finance.Earn(LedgerCategory.Other, DeliveryFeePence);
        foreach (BasketLine line in order.Picked)
        {
            _finance.Today.CostOfSales += line.Qty * _stock.CostPrice(line.Product);
            _stock.RecordSale(line.Product, line.Qty);
        }

        _finance.Today.Transactions++;
        _finance.Today.UnitsSold += order.UnitsPicked;
        DeliveredToday++;
        DeliveredEver++;
        TakingsTodayPence += value + DeliveryFeePence;
        // A full order pleases; one with gaps does not.
        double complete = (double)order.UnitsPicked / Math.Max(1, order.UnitsWanted);
        _customers.Reputation = Math.Clamp(_customers.Reputation + (complete - 0.6) * 0.15, 0, 100);
        OrderChanged?.Invoke(order);
    }

    /// <summary>The driver stopped before the order left: what was picked goes back and the order waits again.</summary>
    internal void PutBack(OnlineOrder order)
    {
        if (order.Status != OnlineOrderStatus.Picking) return;
        foreach (BasketLine line in order.Picked) _stock.ReturnFromCustomer(line.Product, line.Qty);
        order.Picked.Clear();
        order.Status = OnlineOrderStatus.Waiting;
        order.DriverId = 0;
    }

    private void Miss(OnlineOrder order)
    {
        order.Status = OnlineOrderStatus.Missed;
        MissedToday++;
        _customers.Reputation = Math.Max(0, _customers.Reputation - 0.2);
        OrderChanged?.Invoke(order);
    }

    /// <summary>Midnight: anything still waiting has let its customer down.</summary>
    internal void StartDay()
    {
        DeliveredToday = 0;
        MissedToday = 0;
        TakingsTodayPence = 0;
        foreach (OnlineOrder o in _orders)
            if (o.Status == OnlineOrderStatus.Waiting) Miss(o);
    }

    /// <summary>Drops every open order without penalty (the plot was replaced or a game was loaded).</summary>
    internal void Clear() => _orders.Clear();
}
