using System;
using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Economy;

namespace SupermarketTycoon.UI;

/// <summary>
/// The finance screen: profit and loss and cash flow over several periods, the balance sheet with the
/// daily bills, and the bank's loans.
/// </summary>
public partial class FinanceWindow : PanelContainer
{
    private static readonly (string Title, int Days, int Skip)[] Periods =
    {
        ("Today", 1, 0), ("Yesterday", 1, 1), ("Last 7 days", 7, 0), ("Last 28 days", 28, 0),
    };

    private static readonly (LedgerCategory Category, string Name)[] CostLines =
    {
        (LedgerCategory.Wages, "Wages"), (LedgerCategory.Rent, "Ground rent"), (LedgerCategory.BusinessRates, "Business rates"),
        (LedgerCategory.Utilities, "Gas, electricity and water"), (LedgerCategory.Insurance, "Insurance"),
        (LedgerCategory.DeliveryCharges, "Delivery charges"), (LedgerCategory.Marketing, "Marketing"),
        (LedgerCategory.Maintenance, "Maintenance"), (LedgerCategory.Research, "Research"),
        (LedgerCategory.LoanInterest, "Loan interest"), (LedgerCategory.Waste, "Wasted stock"), (LedgerCategory.Other, "Other costs"),
    };

    private Simulation _sim = null!;
    private Tree _profit = null!;
    private Tree _sheet = null!;
    private Tree _loans = null!;
    private Label _summary = null!;
    private Label _message = null!;
    private double _refresh;
    private int _loan;
    private TreeItem _profitRoot = null!;
    private TreeItem _sheetRoot = null!;
    private readonly List<TreeItem> _profitRows = new();
    private readonly List<TreeItem> _sheetRows = new();
    private string _loansShown = "";

    public void Setup()
    {
        Visible = false;
        AnchorLeft = AnchorRight = AnchorTop = AnchorBottom = 0.5f;
        OffsetLeft = -520;
        OffsetRight = 520;
        OffsetTop = -350;
        OffsetBottom = 400;
        AddThemeStyleboxOverride("panel", UIRoot.SolidPanel());

        MarginContainer margin = UIRoot.Margin(14, 10);
        AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        margin.AddChild(column);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 16);
        column.AddChild(header);
        var title = new Label { Text = "Finance" };
        title.AddThemeFontSizeOverride("font_size", 20);
        header.AddChild(title);
        _summary = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, Modulate = new Color(1, 1, 1, 0.8f) };
        header.AddChild(_summary);
        header.AddChild(UIRoot.MakeButton("Close", "Close the finance screen", () => Visible = false));

        var tabs = new TabContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddChild(tabs);

        _profit = StaffWindow.MakeTree(new[] { "", "Today", "Yesterday", "Last 7 days", "Last 28 days", "" }, new[] { 0, 150, 150, 150, 150, 24 }, 0);
        for (int c = 1; c <= 4; c++) _profit.SetColumnTitleAlignment(c, HorizontalAlignment.Right);
        _profitRoot = _profit.CreateItem();
        _profit.Name = "Profit and cash";
        tabs.AddChild(_profit);

        _sheet = StaffWindow.MakeTree(new[] { "", "", "" }, new[] { 0, 220, 24 }, 0);
        _sheetRoot = _sheet.CreateItem();
        _sheet.Name = "Balance sheet and bills";
        _sheet.ColumnTitlesVisible = false;
        tabs.AddChild(_sheet);

        var bank = new VBoxContainer { Name = "Loans" };
        bank.AddThemeConstantOverride("separation", 6);
        tabs.AddChild(bank);
        bank.AddChild(StaffWindow.Heading("What you owe"));
        _loans = StaffWindow.MakeTree(new[] { "Loan", "Borrowed", "Still owed", "Interest a year", "Repaid each day", "Taken out" }, new[] { 0, 130, 130, 130, 140, 150 }, 0);
        _loans.SizeFlagsVertical = SizeFlags.ExpandFill;
        _loans.ItemSelected += () => _loan = _loans.GetSelected()?.GetMetadata(0).AsInt32() ?? 0;
        bank.AddChild(_loans);
        bank.AddChild(UIRoot.MakeButton("Repay the selected loan in full", "Pay off everything still owed on the selected loan", () =>
        {
            if (_loan == 0)
            {
                Say("Select a loan first", true);
                return;
            }

            bool ok = _sim.Finance.RepayLoan(_loan);
            Say(ok ? "Loan repaid" : "Not enough money to repay it", !ok);
            _loan = 0;
            Refresh();
        }));
        bank.AddChild(StaffWindow.Heading("Borrow from the bank"));
        foreach (LoanOffer offer in LoanOffer.All)
        {
            LoanOffer o = offer;
            bank.AddChild(UIRoot.MakeButton(
                $"{o.Name}: {Finance.Format(o.AmountPence)} at {o.Apr * 100:0.0}% a year, repaid over {o.TermDays} days ({Finance.Format(o.DailyRepaymentPence)} a day plus interest)",
                "The money arrives at once. A repayment and the interest are taken every midnight.", () =>
                {
                    Loan? loan = _sim.Finance.TakeLoan(o, _sim.Clock.Day);
                    Say(loan is null ? $"The bank will not lend more than {Finance.Format(Finance.MaxBorrowingPence)} in all" : $"{Finance.Format(o.AmountPence)} is in your account", loan is null);
                    Refresh();
                }));
        }

        bank.AddChild(new Label
        {
            Text = $"The bank allows an overdraft of {Finance.Format(Finance.OverdraftLimitPence)}. Stay beyond it for {Finance.DaysToBankruptcy} midnights running and it calls in the debt.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1, 1, 1, 0.7f),
        });

        _message = new Label();
        column.AddChild(_message);
    }

    public void Bind(Simulation sim)
    {
        _sim = sim;
        _loan = 0;
    }

    public void Open()
    {
        Visible = true;
        Say("", false);
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (!Visible || _sim is null) return;
        _refresh -= delta;
        if (_refresh > 0) return;
        Refresh();
    }

    /// <summary>Adds up a run of days from the ledger history. Skip 1 starts from yesterday.</summary>
    private (long[] Income, long[] Expense, long CostOfSales, long Profit) Sum(int days, int skip)
    {
        IReadOnlyList<DayLedger> history = _sim.Finance.History;
        int n = Enum.GetValues<LedgerCategory>().Length;
        long[] income = new long[n], expense = new long[n];
        long cost = 0, profit = 0;
        for (int i = history.Count - 1 - skip, taken = 0; i >= 0 && taken < days; i--, taken++)
        {
            DayLedger d = history[i];
            for (int c = 0; c < n; c++)
            {
                income[c] += d.Income[c];
                expense[c] += d.Expense[c];
            }

            cost += d.CostOfSales;
            profit += d.NetProfit;
        }

        return (income, expense, cost, profit);
    }

    private void Refresh()
    {
        _refresh = 0.5;
        Finance f = _sim.Finance;
        var sums = new (long[] Income, long[] Expense, long CostOfSales, long Profit)[Periods.Length];
        for (int p = 0; p < Periods.Length; p++) sums[p] = Sum(Periods[p].Days, Periods[p].Skip);

        // Rows are made once and then updated in place, so the list does not jump while it is being read.
        int profitRow = 0;
        TreeItem NextProfitRow()
        {
            if (profitRow == _profitRows.Count) _profitRows.Add(_profit.CreateItem(_profitRoot));
            return _profitRows[profitRow++];
        }

        void Row(string name, Func<int, long> value, bool bold = false, bool cost = false)
        {
            TreeItem row = NextProfitRow();
            row.SetText(0, name);
            for (int p = 0; p < Periods.Length; p++)
            {
                long v = value(p);
                row.SetText(p + 1, v == 0 ? "–" : cost ? Finance.Format(-v) : Finance.Format(v));
                row.SetTextAlignment(p + 1, HorizontalAlignment.Right);
                if (bold) row.SetCustomColor(p + 1, v < 0 ? new Color("#ff7b6b") : new Color("#c8f0c8"));
            }

            if (bold) row.SetCustomColor(0, new Color("#ffd866"));
        }

        const int sales = (int)LedgerCategory.Sales;
        Row("Sales", p => sums[p].Income[sales]);
        Row("Cost of the goods sold", p => sums[p].CostOfSales, cost: true);
        Row("Gross profit", p => sums[p].Income[sales] - sums[p].CostOfSales, bold: true);
        foreach ((LedgerCategory category, string name) in CostLines)
        {
            LedgerCategory c = category;
            Row(name, p => sums[p].Expense[(int)c], cost: true);
        }

        Row("Net profit", p => sums[p].Profit, bold: true);
        NextProfitRow();
        Row("Cash paid for stock", p => sums[p].Expense[(int)LedgerCategory.StockPurchases], cost: true);
        Row("Cash paid for building and equipment", p => sums[p].Expense[(int)LedgerCategory.Construction], cost: true);
        Row("Loans drawn", p => sums[p].Income[(int)LedgerCategory.LoanDrawn]);
        Row("Loan capital repaid", p => sums[p].Expense[(int)LedgerCategory.LoanCapital], cost: true);
        Row("Change in cash", p =>
        {
            long change = 0;
            for (int c = 0; c < sums[p].Income.Length; c++)
            {
                change += sums[p].Income[c];
                if (c != (int)LedgerCategory.Waste) change -= sums[p].Expense[c];
            }

            return change;
        }, bold: true);

        long stock = _sim.Stock.StockValue(), fixedAssets = BuildingValue.Of(_sim.Building), owed = f.TotalBorrowedPence;
        DailyOverheads bills = _sim.Overheads;
        int sheetRow = 0;
        TreeItem NextSheetRow()
        {
            if (sheetRow == _sheetRows.Count) _sheetRows.Add(_sheet.CreateItem(_sheetRoot));
            return _sheetRows[sheetRow++];
        }

        void Line(string name, string value, bool bold = false)
        {
            TreeItem row = NextSheetRow();
            row.SetText(0, name);
            row.SetText(1, value);
            row.SetTextAlignment(1, HorizontalAlignment.Right);
            if (bold) row.SetCustomColor(0, new Color("#ffd866"));
        }

        Line("What the business owns", "", true);
        Line("Cash in the bank", Finance.Format(f.Balance));
        Line("Stock, at what it cost (shelves, warehouse and on order)", Finance.Format(stock));
        Line("Building and equipment, at what they cost", Finance.Format(fixedAssets));
        Line("Total", Finance.Format(f.Balance + stock + fixedAssets));
        Line("What the business owes", "", true);
        Line("Bank loans", Finance.Format(owed));
        Line("Net worth", Finance.Format(f.Balance + stock + fixedAssets - owed), true);
        NextSheetRow();
        Line("The bills each midnight", "", true);
        Line($"Ground rent ({_sim.Building.WidthTiles} × {_sim.Building.DepthTiles} m plot)", Finance.Format(bills.RentPence));
        Line("Business rates (indoor floor area)", Finance.Format(bills.RatesPence));
        Line("Gas, electricity and water (floor area, refrigeration, tills)", Finance.Format(bills.UtilitiesPence));
        Line("Insurance (value of building and equipment)", Finance.Format(bills.InsurancePence));
        Line("Wages on a typical day", Finance.Format(_sim.Staff.DailyWageBill));
        long repayments = 0;
        foreach (Loan l in f.Loans) repayments += l.DailyRepaymentPence + (long)Math.Round(l.OutstandingPence * l.Apr / 365.0);
        Line("Loan repayments and interest", Finance.Format(repayments));
        Line("Total to find each day", Finance.Format(bills.Total + _sim.Staff.DailyWageBill + repayments), true);

        var signature = new System.Text.StringBuilder();
        foreach (Loan l in f.Loans) signature.Append(l.Id).Append(':').Append(l.OutstandingPence).Append(';');
        if (signature.ToString() != _loansShown)
        {
            _loansShown = signature.ToString();
            RebuildLoans(f);
        }

        string warning = f.Balance < -Finance.OverdraftLimitPence
            ? $"   Beyond the overdraft limit: {Finance.DaysToBankruptcy - f.DaysOverLimit} midnights left to put it right"
            : f.Balance < 0 ? "   Overdrawn" : "";
        _summary.Text = $"Cash {Finance.Format(f.Balance)}   Profit today {Finance.Format(sums[0].Profit)}   Owed to the bank {Finance.Format(owed)}{warning}";
    }

    private void RebuildLoans(Finance f)
    {
        _loans.Clear();
        TreeItem loans = _loans.CreateItem();
        foreach (Loan l in f.Loans)
        {
            TreeItem row = _loans.CreateItem(loans);
            row.SetMetadata(0, l.Id);
            row.SetText(0, l.Name);
            row.SetText(1, Finance.Format(l.PrincipalPence));
            row.SetText(2, Finance.Format(l.OutstandingPence));
            row.SetText(3, $"{l.Apr * 100:0.0}%");
            row.SetText(4, Finance.Format(l.DailyRepaymentPence));
            row.SetText(5, Core.Time.GameClock.StartDate.AddDays(l.TakenDay).ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture));
            if (l.Id == _loan) row.Select(0);
        }
    }

    private void Say(string text, bool isError)
    {
        _message.Text = text;
        _message.AddThemeColorOverride("font_color", isError ? new Color("#ff7b6b") : new Color("#c8f0c8"));
    }
}
