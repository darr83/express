using System.Text;
using Godot;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Customers;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Views;

namespace SupermarketTycoon.UI;

/// <summary>The customers screen: how trading is going today, why sales are being lost, and what people are saying.</summary>
public partial class CustomersWindow : PanelContainer
{
    private Simulation _sim = null!;
    private Label _summary = null!;
    private Label _lost = null!;
    private Label _tills = null!;
    private ItemList _thoughts = null!;
    private double _refresh;
    private int _shownThoughts = -1;
    private string _lastThought = "";

    public void Setup()
    {
        Visible = false;
        AnchorLeft = AnchorRight = AnchorTop = AnchorBottom = 0.5f;
        OffsetLeft = -470;
        OffsetRight = 470;
        OffsetTop = -300;
        OffsetBottom = 300;
        AddThemeStyleboxOverride("panel", UIRoot.SolidPanel());

        MarginContainer margin = UIRoot.Margin(14, 10);
        AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        margin.AddChild(column);

        var header = new HBoxContainer();
        column.AddChild(header);
        var title = new Label { Text = "Customers", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        title.AddThemeFontSizeOverride("font_size", 20);
        header.AddChild(title);
        header.AddChild(UIRoot.MakeButton("Close", "Close the customers screen", () => Visible = false));

        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 30);
        column.AddChild(top);
        _summary = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        _lost = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        _tills = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        top.AddChild(_summary);
        top.AddChild(_lost);
        top.AddChild(_tills);

        var heading = new Label { Text = "What customers are saying" };
        heading.AddThemeColorOverride("font_color", new Color("#ffd866"));
        column.AddChild(heading);
        _thoughts = new ItemList { SizeFlagsVertical = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        column.AddChild(_thoughts);
    }

    public void Bind(Simulation sim)
    {
        _sim = sim;
        _shownThoughts = -1;
    }

    public void Open()
    {
        Visible = true;
        _refresh = 0;
    }

    public override void _Process(double delta)
    {
        if (!Visible || _sim is null) return;
        _refresh -= delta;
        if (_refresh > 0) return;
        _refresh = 0.4;

        CustomerSystem cs = _sim.Customers;
        CustomerStats t = cs.Today;
        _summary.Text =
            $"{UIRoot.TradingText(cs, _sim)}\n" +
            $"Hours  {Clock(cs.OpensAt)} to {Clock(cs.ClosesAt)}, Sunday {Clock(cs.SundayOpensAt)} to {Clock(cs.SundayClosesAt)}\n\n" +
            $"In the store now   {cs.Customers.Count} of {cs.Capacity}\n" +
            $"Arriving   about {cs.ArrivalsPerHour:0} an hour\n\n" +
            $"Today\n" +
            $"Came in   {t.Entered}\n" +
            $"Paid   {t.Served}\n" +
            $"Left with nothing   {t.LeftEmptyHanded}\n" +
            $"Walked out of a queue   {t.WalkedOutOfQueue}\n" +
            $"Takings   {Finance.Format(_sim.Finance.Today.Income[(int)LedgerCategory.Sales])}\n" +
            $"Items sold   {_sim.Finance.Today.UnitsSold}\n" +
            (t.Served > 0 ? $"Average basket   {Finance.Format(_sim.Finance.Today.Income[(int)LedgerCategory.Sales] / t.Served)}\n" : "");

        _lost.Text =
            "Things people could not buy today\n" +
            $"Sold out   {t.LostSales[(int)LostSaleReason.OutOfStock]}\n" +
            $"Not sold here   {t.LostSales[(int)LostSaleReason.NotStocked]}\n" +
            $"Too expensive   {t.LostSales[(int)LostSaleReason.TooExpensive]}\n" +
            $"Could not be reached   {t.LostSales[(int)LostSaleReason.CouldNotReach]}\n" +
            $"Counter not staffed   {t.LostSales[(int)LostSaleReason.CounterClosed]}\n" +
            $"Stolen   {t.StolenUnits} units ({t.ThievesCaught} thieves caught)\n" +
            $"Age checks nobody came to   {t.AgeRefusals}\n\n" +
            $"Satisfaction today   {(t.Departed > 0 ? $"{t.AverageSatisfaction:0} out of 100" : "nobody has left yet")}\n" +
            $"Reputation   {cs.Reputation:0} out of 100\n" +
            $"Customers served so far   {cs.ServedAllTime}";

        var tills = new StringBuilder("Checkouts\n");
        if (cs.Lanes.Count == 0) tills.Append("None built");
        foreach (CheckoutLane lane in cs.Lanes.Values)
            tills.Append($"{lane.Def.DisplayName}\n   queue {lane.Queue.Count}, served {lane.ServedToday}\n");
        _tills.Text = tills.ToString();

        // Only rebuild the list when something new has been said.
        string last = cs.Thoughts.Count > 0 ? cs.Thoughts[^1] : "";
        if (cs.Thoughts.Count == _shownThoughts && last == _lastThought) return;
        _shownThoughts = cs.Thoughts.Count;
        _lastThought = last;
        _thoughts.Clear();
        for (int i = cs.Thoughts.Count - 1; i >= 0; i--) _thoughts.AddItem(cs.Thoughts[i], null, false);
    }

    public static string Clock(int minutes) => $"{minutes / 60:00}:{minutes % 60:00}";
}

/// <summary>A small card about one customer, shown after clicking them.</summary>
public partial class CustomerCard : PanelContainer
{
    private Simulation _sim = null!;
    private CustomerView _view = null!;
    private Label _name = null!;
    private Label _body = null!;
    private Customer? _customer;

    public Customer? Customer => Visible ? _customer : null;

    public void Setup(CustomerView view)
    {
        _view = view;
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft);
        OffsetLeft = 232;
        OffsetRight = 592;
        OffsetBottom = -44;
        OffsetTop = -250;
        GrowVertical = GrowDirection.Begin;
        AddThemeStyleboxOverride("panel", UIRoot.SolidPanel());

        MarginContainer margin = UIRoot.Margin(10, 8);
        AddChild(margin);
        var column = new VBoxContainer();
        margin.AddChild(column);
        var header = new HBoxContainer();
        column.AddChild(header);
        _name = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _name.AddThemeFontSizeOverride("font_size", 18);
        header.AddChild(_name);
        header.AddChild(UIRoot.MakeButton("×", "Close", Close));
        _body = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(330, 0) };
        column.AddChild(_body);
    }

    public void Bind(Simulation sim)
    {
        _sim = sim;
        Close();
    }

    public void Show(Customer customer)
    {
        _customer = customer;
        _view.HighlightedId = customer.Id;
        Visible = true;
        Refresh();
    }

    public void Close()
    {
        Visible = false;
        _customer = null;
        if (_view is not null) _view.HighlightedId = 0;
    }

    public override void _Process(double delta)
    {
        if (Visible) Refresh();
    }

    private void Refresh()
    {
        Customer? c = _customer;
        if (c is null) return;
        bool here = false;
        foreach (Customer other in _sim.Customers.Customers)
            if (ReferenceEquals(other, c)) here = true;

        _name.Text = c.Name;
        string doing = !here ? "Has left the store" : c.State switch
        {
            CustomerState.Shopping => "Walking to a shelf",
            CustomerState.Browsing => "Choosing",
            CustomerState.ToCheckout => "Heading for the checkout",
            CustomerState.Queueing => $"Queueing ({c.QueueWait:0} min so far)",
            CustomerState.Paying => "Paying",
            _ => "Leaving",
        };
        string money = c.PaidPence > 0
            ? $"Paid {Finance.Format(c.PaidPence)} for {c.UnitsBought} items"
            : $"Basket: {c.BasketUnits} items, {Finance.Format(c.BasketValuePence)} of a {Finance.Format(c.BudgetPence)} budget";
        _body.Text =
            $"{c.Profile.Name}\n{doing}\n" +
            $"List: {c.ListLength} things, {c.ItemsFound} found, {c.ItemsMissed} not found\n" +
            $"{money}\n" +
            $"Satisfaction: {System.Math.Clamp(c.Satisfaction, 0, 100):0} out of 100" +
            (c.Thought.Length > 0 ? $"\n“{c.Thought}”" : "");
    }
}
