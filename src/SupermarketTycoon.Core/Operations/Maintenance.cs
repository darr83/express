using System;
using System.Collections.Generic;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Customers;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Stock;
using SupermarketTycoon.Core.Time;

namespace SupermarketTycoon.Core.Operations;

/// <summary>A piece of equipment that has stopped working.</summary>
public sealed class Breakdown
{
    public required int ObjectId { get; init; }

    /// <summary>When it failed, in minutes since the game began.</summary>
    public required double Since { get; init; }

    /// <summary>When the outside engineer will have it fixed, or -1 if none has been called.</summary>
    public double EngineerDueAt { get; internal set; } = -1;

    /// <summary>True once the food inside has been lost.</summary>
    public bool Spoiled { get; internal set; }

    /// <summary>The technician working on it, or 0.</summary>
    public int TechnicianId { get; internal set; }
}

/// <summary>
/// Breakdowns of refrigeration, tills and ovens. A broken till serves nobody; a broken chiller or freezer
/// loses its stock if it is not mended in time. A maintenance technician on shift mends things; otherwise
/// an engineer can be called out for a fee.
/// </summary>
public sealed class MaintenanceSystem
{
    /// <summary>Chance that any one powered item fails on a given day.</summary>
    public const double DailyBreakdownChance = 0.012;
    public const long EngineerFeePence = 180_00;
    public const double EngineerMinutes = 120;
    public const double TechnicianMinutes = 30;

    /// <summary>Minutes a chiller or freezer can be off before the food in it is lost.</summary>
    public const double SpoilAfterMinutes = 180;

    private readonly BuildingModel _building;
    private readonly StoreStock _stock;
    private readonly Finance _finance;
    private readonly GameClock _clock;
    private readonly CustomerSystem _customers;
    private readonly Random _rng;
    private readonly Dictionary<int, Breakdown> _broken = new();

    public MaintenanceSystem(BuildingModel building, StoreStock stock, Finance finance, GameClock clock, CustomerSystem customers, int seed)
    {
        _building = building;
        _stock = stock;
        _finance = finance;
        _clock = clock;
        _customers = customers;
        _rng = new Random(seed ^ 0x4D54);
    }

    public IReadOnlyDictionary<int, Breakdown> Broken => _broken;

    /// <summary>Multiplier on the chance of breakdowns (research and a technician on the books lower it).</summary>
    public double BreakdownFactor { get; set; } = 1.0;

    /// <summary>Sandbox option: nothing ever breaks down.</summary>
    public bool Disabled { get; set; }

    public event Action<int>? BrokeDown;
    public event Action<int>? Repaired;

    /// <summary>Raised when a broken chiller or freezer loses its stock: the object and the units lost.</summary>
    public event Action<int, int>? StockSpoiled;

    /// <summary>True for equipment with something in it to go wrong.</summary>
    public static bool CanBreak(EquipmentDef def) =>
        def.Temperature != TemperatureClass.Ambient || def.Checkout != CheckoutKind.None || def.ServedBy == "Baker";

    public bool IsBroken(int objectId) => _broken.ContainsKey(objectId);

    /// <summary>Makes something fail now. False if it cannot break or already has.</summary>
    public bool Break(int objectId)
    {
        if (_broken.ContainsKey(objectId) || !_building.Objects.TryGetValue(objectId, out PlacedObject? o) || !CanBreak(_building.DefOf(o))) return false;
        _broken[objectId] = new Breakdown { ObjectId = objectId, Since = _clock.TotalMinutes };
        _customers.OutOfOrder.Add(objectId);
        BrokeDown?.Invoke(objectId);
        return true;
    }

    /// <summary>Pays for an engineer, who has it working again in two hours.</summary>
    public bool CallEngineer(int objectId)
    {
        if (!_broken.TryGetValue(objectId, out Breakdown? b) || b.EngineerDueAt >= 0) return false;
        if (!_finance.TrySpend(LedgerCategory.Maintenance, EngineerFeePence)) return false;
        b.EngineerDueAt = _clock.TotalMinutes + EngineerMinutes;
        return true;
    }

    public void Repair(int objectId)
    {
        if (!_broken.Remove(objectId)) return;
        _customers.OutOfOrder.Remove(objectId);
        Repaired?.Invoke(objectId);
    }

    internal void StartDay()
    {
        if (Disabled) return;
        var ids = new List<int>(_building.Objects.Keys);
        ids.Sort();
        foreach (int id in ids)
        {
            if (_broken.ContainsKey(id) || !CanBreak(_building.DefOf(_building.Objects[id]))) continue;
            if (_rng.NextDouble() < DailyBreakdownChance * BreakdownFactor) Break(id);
        }
    }

    public void Update(double minutes)
    {
        if (_broken.Count == 0) return;
        double now = _clock.TotalMinutes;
        List<int>? done = null;
        foreach (Breakdown b in _broken.Values)
        {
            if (!_building.Objects.TryGetValue(b.ObjectId, out PlacedObject? o) || (b.EngineerDueAt >= 0 && now >= b.EngineerDueAt))
            {
                (done ??= new List<int>()).Add(b.ObjectId);
                continue;
            }

            if (b.Spoiled || now - b.Since < SpoilAfterMinutes || _building.DefOf(o).Temperature == TemperatureClass.Ambient) continue;
            b.Spoiled = true;
            int lost = _stock.SpoilFixture(b.ObjectId);
            if (lost > 0) StockSpoiled?.Invoke(b.ObjectId, lost);
        }

        if (done is null) return;
        foreach (int id in done) Repair(id);
    }

    internal void Restore(IEnumerable<(int ObjectId, double Since, double EngineerDueAt, bool Spoiled)> broken)
    {
        _broken.Clear();
        _customers.OutOfOrder.Clear();
        foreach ((int id, double since, double due, bool spoiled) in broken)
        {
            if (!_building.Objects.ContainsKey(id)) continue;
            _broken[id] = new Breakdown { ObjectId = id, Since = since, EngineerDueAt = due, Spoiled = spoiled };
            _customers.OutOfOrder.Add(id);
        }
    }
}
