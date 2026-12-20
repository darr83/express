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

    /// <summary>Money borrowed from the bank (income only).</summary>
    LoanDrawn,
}

/// <summary>A loan the bank will offer.</summary>
public sealed record LoanOffer(string Name, long AmountPence, int TermDays, double Apr)
{
    public static readonly IReadOnlyList<LoanOffer> All = new[]
    {
        new LoanOffer("Small business loan", 10_000_00, 180, 0.075),
        new LoanOffer("Equipment loan", 25_000_00, 365, 0.080),
        new LoanOffer("Expansion loan", 50_000_00, 365, 0.085),
        new LoanOffer("Development loan", 100_000_00, 730, 0.090),
    };

    public long DailyRepaymentPence => (AmountPence + TermDays - 1) / TermDays;
}

/// <summary>Money owed to the bank. Capital is repaid a little every day, with interest on what is left.</summary>
public sealed class Loan
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required long PrincipalPence { get; init; }
    public required double Apr { get; init; }
    public required long DailyRepaymentPence { get; init; }
    public required int TakenDay { get; init; }
    public long OutstandingPence { get; internal set; }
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

    /// <summary>What the goods sold today cost to buy. Sales less this is the gross profit.</summary>
    public long CostOfSales { get; set; }

    /// <summary>Running costs, cash or not, that count against profit (everything but stock, building and loan capital).</summary>
    public long OperatingCosts
    {
        get
        {
            long sum = 0;
            for (int i = 0; i < Expense.Length; i++)
            {
                var c = (LedgerCategory)i;
                if (c is LedgerCategory.StockPurchases or LedgerCategory.Construction or LedgerCategory.LoanCapital) continue;
                sum += Expense[i];
            }

            return sum;
        }
    }

    /// <summary>Profit for the day: sales, less what the goods cost, less running costs and waste.</summary>
    public long NetProfit => Income[(int)LedgerCategory.Sales] - CostOfSales - OperatingCosts;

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

    /// <summary>The most the bank will lend in total.</summary>
    public const long MaxBorrowingPence = 250_000_00;

    /// <summary>How far below zero the account may go before the bank starts counting days.</summary>
    public const long OverdraftLimitPence = 20_000_00;

    /// <summary>Days beyond the overdraft limit before the bank calls in the debt.</summary>
    public const int DaysToBankruptcy = 7;

    private readonly List<Loan> _loans = new();
    private int _nextLoanId = 1;

    public IReadOnlyList<Loan> Loans => _loans;

    /// <summary>Consecutive midnights spent beyond the overdraft limit.</summary>
    public int DaysOverLimit { get; private set; }

    /// <summary>True once the bank has called in the debt. The game carries on only if the player chooses to.</summary>
    public bool Bankrupt { get; private set; }

    /// <summary>Raised once when the store goes bankrupt.</summary>
    public event Action? WentBankrupt;

    public long TotalBorrowedPence
    {
        get
        {
            long sum = 0;
            foreach (Loan l in _loans) sum += l.OutstandingPence;
            return sum;
        }
    }

    public bool CanBorrow(LoanOffer offer) => TotalBorrowedPence + offer.AmountPence <= MaxBorrowingPence;

    /// <summary>Takes a loan: the money arrives at once and is repaid daily over the term.</summary>
    public Loan? TakeLoan(LoanOffer offer, int today)
    {
        if (!CanBorrow(offer)) return null;
        var loan = new Loan
        {
            Id = _nextLoanId++, Name = offer.Name, PrincipalPence = offer.AmountPence, Apr = offer.Apr,
            DailyRepaymentPence = offer.DailyRepaymentPence, TakenDay = today, OutstandingPence = offer.AmountPence,
        };
        _loans.Add(loan);
        Earn(LedgerCategory.LoanDrawn, offer.AmountPence);
        return loan;
    }

    /// <summary>Pays a loan off in full, if there is the money.</summary>
    public bool RepayLoan(int loanId)
    {
        Loan? loan = _loans.Find(l => l.Id == loanId);
        if (loan is null || !TrySpend(LedgerCategory.LoanCapital, loan.OutstandingPence)) return false;
        _loans.Remove(loan);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Midnight: interest and the day's repayment on every loan, then the overdraft check.</summary>
    public void EndDay()
    {
        for (int i = _loans.Count - 1; i >= 0; i--)
        {
            Loan loan = _loans[i];
            Spend(LedgerCategory.LoanInterest, (long)Math.Round(loan.OutstandingPence * loan.Apr / 365.0));
            long capital = Math.Min(loan.DailyRepaymentPence, loan.OutstandingPence);
            Spend(LedgerCategory.LoanCapital, capital);
            loan.OutstandingPence -= capital;
            if (loan.OutstandingPence <= 0) _loans.RemoveAt(i);
        }

        if (UnlimitedMoney || Balance >= -OverdraftLimitPence)
        {
            DaysOverLimit = 0;
            return;
        }

        DaysOverLimit++;
        if (DaysOverLimit >= DaysToBankruptcy && !Bankrupt)
        {
            Bankrupt = true;
            WentBankrupt?.Invoke();
        }
    }

    /// <summary>The player chose to carry on after bankruptcy: the debts are written off and money no longer limits anything.</summary>
    public void ContinueAsSandbox()
    {
        Bankrupt = false;
        DaysOverLimit = 0;
        UnlimitedMoney = true;
        _loans.Clear();
        if (Balance < 0) Balance = 0;
        Changed?.Invoke();
    }

    /// <summary>Gives back money already paid (a short delivery, a cancelled order, something sold back).</summary>
    public void Refund(LedgerCategory category, long pence)
    {
        if (pence <= 0) return;
        if (!UnlimitedMoney) Balance += pence;
        Today.Expense[(int)category] -= pence;
        Changed?.Invoke();
    }

    internal void RestoreLoans(IEnumerable<Loan> loans, int daysOverLimit, bool bankrupt)
    {
        _loans.Clear();
        _loans.AddRange(loans);
        foreach (Loan l in _loans) _nextLoanId = Math.Max(_nextLoanId, l.Id + 1);
        DaysOverLimit = daysOverLimit;
        Bankrupt = bankrupt;
    }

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
