using System;
using System.Collections.Generic;

namespace SupermarketTycoon.Core.Economy;

/// <summary>What money was spent on or came from. Reports are grouped by these.</summary>
public enum LedgerCategory
{
    Sales,
    StockPurchases,
    Construction,
    Wages,
    Utilities,
    Rent,
    Maintenance,
    DeliveryCharges,
    Marketing,
    Insurance,
    BusinessRates,
    Research,
    LoanInterest,
    LoanCapital,
    Waste,
    Other,
}

/// <summary>Money in and out for one day.</summary>
public sealed class DayLedger
{
    public int Day { get; init; }
    public long[] Income { get; } = new long[Enum.GetValues<LedgerCategory>().Length];
    public long[] Expense { get; } = new long[Enum.GetValues<LedgerCategory>().Length];

    public long TotalIncome
    {
        get
        {
            long sum = 0;
            foreach (long v in Income) sum += v;
            return sum;
        }
    }

    /// <summary>Money spent, excluding the written-down value of wasted stock (which was paid for when bought).</summary>
    public long TotalExpense
    {
        get
        {
            long sum = 0;
            for (int i = 0; i < Expense.Length; i++)
                if (i != (int)LedgerCategory.Waste) sum += Expense[i];
            return sum;
        }
    }

    public int Transactions { get; set; }
    public int Customers { get; set; }
    public int UnitsSold { get; set; }
}

/// <summary>The store's cash and a day-by-day record of where it went. Amounts are whole pence.</summary>
public sealed class Finance
{
    /// <summary>How many days of history are kept.</summary>
    public const int HistoryDays = 400;

    private readonly List<DayLedger> _history = new();

    public Finance(long startingBalancePence, bool unlimitedMoney = false)
    {
        Balance = startingBalancePence;
        UnlimitedMoney = unlimitedMoney;
        _history.Add(new DayLedger { Day = 0 });
    }

    public long Balance { get; private set; }

    /// <summary>Sandbox option: nothing is ever refused for lack of money.</summary>
    public bool UnlimitedMoney { get; set; }

    public DayLedger Today => _history[^1];
    public IReadOnlyList<DayLedger> History => _history;

    public event Action? Changed;

    public bool CanAfford(long pence) => UnlimitedMoney || pence <= Balance;

    /// <summary>Pays for something if there is enough money. Returns false and changes nothing otherwise.</summary>
    public bool TrySpend(LedgerCategory category, long pence)
    {
        if (pence < 0) throw new ArgumentOutOfRangeException(nameof(pence));
        if (!CanAfford(pence)) return false;
        Spend(category, pence);
        return true;
    }

    /// <summary>Pays for something that cannot be refused (wages, interest). The balance may go negative.</summary>
    public void Spend(LedgerCategory category, long pence)
    {
        if (pence == 0) return;
        if (!UnlimitedMoney) Balance -= pence;
        Today.Expense[(int)category] += pence;
        Changed?.Invoke();
    }

    public void Earn(LedgerCategory category, long pence)
    {
        if (pence == 0) return;
        Balance += pence;
        Today.Income[(int)category] += pence;
        Changed?.Invoke();
    }

    /// <summary>Records the cost value of stock that was thrown away. No cash moves.</summary>
    public void RecordWaste(long pence)
    {
        Today.Expense[(int)LedgerCategory.Waste] += pence;
        Changed?.Invoke();
    }

    /// <summary>Starts a new day's ledger.</summary>
    public void StartDay(int day)
    {
        _history.Add(new DayLedger { Day = day });
        if (_history.Count > HistoryDays) _history.RemoveAt(0);
        Changed?.Invoke();
    }

    /// <summary>Replaces all state when a save is loaded.</summary>
    public void Restore(long balance, IEnumerable<DayLedger> history)
    {
        Balance = balance;
        _history.Clear();
        _history.AddRange(history);
        if (_history.Count == 0) _history.Add(new DayLedger { Day = 0 });
    }

    public static string Format(long pence)
    {
        bool negative = pence < 0;
        long abs = Math.Abs(pence);
        string text = abs % 100 == 0 ? $"£{abs / 100:N0}" : $"£{abs / 100:N0}.{abs % 100:00}";
        return negative ? "-" + text : text;
    }

    /// <summary>A price with pence always shown, as on a shelf label.</summary>
    public static string FormatPrice(long pence) => $"£{pence / 100}.{Math.Abs(pence % 100):00}";
}
