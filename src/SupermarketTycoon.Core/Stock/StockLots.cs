using System;
using System.Collections.Generic;

namespace SupermarketTycoon.Core.Stock;

/// <summary>A quantity of one product that all expires on the same day.</summary>
public readonly record struct StockLot(int Qty, int ExpiryDay);

/// <summary>
/// The lots of one product in one place, oldest first. Stock is always taken from the oldest lot, so
/// rotation (first in, first out) happens by itself.
/// </summary>
public sealed class LotList
{
    private readonly List<StockLot> _lots = new();

    public int Total { get; private set; }
    public IReadOnlyList<StockLot> Lots => _lots;

    /// <summary>The day the oldest stock expires, or int.MaxValue if there is none.</summary>
    public int EarliestExpiry => _lots.Count > 0 ? _lots[0].ExpiryDay : int.MaxValue;

    public void Add(int qty, int expiryDay)
    {
        if (qty <= 0) return;
        int i = 0;
        while (i < _lots.Count && _lots[i].ExpiryDay < expiryDay) i++;
        if (i < _lots.Count && _lots[i].ExpiryDay == expiryDay) _lots[i] = new StockLot(_lots[i].Qty + qty, expiryDay);
        else _lots.Insert(i, new StockLot(qty, expiryDay));
        Total += qty;
    }

    /// <summary>Moves up to <paramref name="qty"/> units, oldest first, into another list. Returns how many moved.</summary>
    public int MoveTo(LotList target, int qty)
    {
        int moved = 0;
        while (qty > 0 && _lots.Count > 0)
        {
            StockLot lot = _lots[0];
            int take = Math.Min(qty, lot.Qty);
            target.Add(take, lot.ExpiryDay);
            if (take == lot.Qty) _lots.RemoveAt(0);
            else _lots[0] = new StockLot(lot.Qty - take, lot.ExpiryDay);
            qty -= take;
            moved += take;
        }

        Total -= moved;
        return moved;
    }

    /// <summary>Removes up to <paramref name="qty"/> units, oldest first. Returns how many were removed.</summary>
    public int Take(int qty)
    {
        int taken = 0;
        while (qty > 0 && _lots.Count > 0)
        {
            StockLot lot = _lots[0];
            int take = Math.Min(qty, lot.Qty);
            if (take == lot.Qty) _lots.RemoveAt(0);
            else _lots[0] = new StockLot(lot.Qty - take, lot.ExpiryDay);
            qty -= take;
            taken += take;
        }

        Total -= taken;
        return taken;
    }

    /// <summary>Removes everything that expired before <paramref name="day"/>. Returns the quantity removed.</summary>
    public int RemoveExpired(int day)
    {
        int removed = 0;
        while (_lots.Count > 0 && _lots[0].ExpiryDay < day)
        {
            removed += _lots[0].Qty;
            _lots.RemoveAt(0);
        }

        Total -= removed;
        return removed;
    }

    public void Clear()
    {
        _lots.Clear();
        Total = 0;
    }
}
