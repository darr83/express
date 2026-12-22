using System;
using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Products;
using SupermarketTycoon.Core.Stock;

namespace SupermarketTycoon.UI;

/// <summary>
/// The products screen: every product by department, with its cost, selling price, margin and stock,
/// and the controls for changing a price and ordering cases from the wholesaler.
/// </summary>
public partial class ProductsWindow : PanelContainer
{
    private const int ColName = 0, ColBrand = 1, ColCost = 2, ColPrice = 3, ColMargin = 4, ColShelf = 5, ColWarehouse = 6, ColCase = 7;

    private readonly Dictionary<int, TreeItem> _rows = new();
    private Simulation _sim = null!;
    private ItemList _departments = null!;
    private Tree _tree = null!;
    private Label _storage = null!;
    private Label _selected = null!;
    private Label _message = null!;
    private SpinBox _price = null!;
    private CheckBox _rangedOnly = null!;
    private LineEdit _search = null!;
    private HBoxContainer _actions = null!;
    private int _department;
    private int _product = -1;
    private bool _numbersDirty;

    public void Setup()
    {
        Visible = false;
        AnchorLeft = AnchorRight = AnchorTop = AnchorBottom = 0.5f;
        OffsetLeft = -600;
        OffsetRight = 600;
        OffsetTop = -330;
        OffsetBottom = 330;
        AddThemeStyleboxOverride("panel", UIRoot.SolidPanel());

        MarginContainer margin = UIRoot.Margin(12, 10);
        AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        margin.AddChild(column);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 12);
        column.AddChild(header);
        var title = new Label { Text = "Products and stock" };
        title.AddThemeFontSizeOverride("font_size", 20);
        header.AddChild(title);
        _storage = new Label { Modulate = new Color(1, 1, 1, 0.8f) };
        header.AddChild(_storage);
        header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _rangedOnly = new CheckBox { Text = "On my shelves only", FocusMode = FocusModeEnum.None };
        _rangedOnly.Toggled += _ => RebuildRows();
        header.AddChild(_rangedOnly);
        _search = new LineEdit { PlaceholderText = "Search this department", CustomMinimumSize = new Vector2(220, 0), ClearButtonEnabled = true };
        _search.TextChanged += _ => RebuildRows();
        header.AddChild(_search);
        header.AddChild(UIRoot.MakeButton("Close", "Close the products screen", () => Visible = false));

        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 8);
        column.AddChild(body);

        _departments = new ItemList { CustomMinimumSize = new Vector2(230, 0), FocusMode = FocusModeEnum.None };
        _departments.ItemSelected += index =>
        {
            _department = (int)index;
            RebuildRows();
        };
        body.AddChild(_departments);

        _tree = new Tree
        {
            Columns = 8,
            ColumnTitlesVisible = true,
            HideRoot = true,
            SelectMode = Tree.SelectModeEnum.Row,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
        };
        string[] titles = { "Product", "Brand", "Cost", "Price", "Margin", "On shelf", "Warehouse", "Case of" };
        int[] widths = { 0, 160, 70, 70, 74, 90, 108, 86 };
        for (int i = 0; i < titles.Length; i++)
        {
            _tree.SetColumnTitle(i, titles[i]);
            _tree.SetColumnExpand(i, i == ColName);
            if (widths[i] > 0) _tree.SetColumnCustomMinimumWidth(i, widths[i]);
            if (i >= ColCost) _tree.SetColumnTitleAlignment(i, HorizontalAlignment.Right);
        }

        _tree.ItemSelected += OnRowSelected;
        body.AddChild(_tree);

        _actions = new HBoxContainer();
        _actions.AddThemeConstantOverride("separation", 8);
        column.AddChild(_actions);
        _selected = new Label { Text = "Select a product", CustomMinimumSize = new Vector2(330, 0), ClipText = true };
        _actions.AddChild(_selected);
        _actions.AddChild(new Label { Text = "Price £" });
        _price = new SpinBox { MinValue = 0.01, MaxValue = 9999.99, Step = 0.01, CustomMinimumSize = new Vector2(110, 0), Editable = false };
        _price.ValueChanged += OnPriceEdited;
        _actions.AddChild(_price);
        _actions.AddChild(UIRoot.MakeButton("Use RRP", "Go back to the recommended retail price", () =>
        {
            if (_product >= 0) _sim.Stock.SetRetailPrice(_product, _sim.Stock.Catalog[_product].RrpPence);
        }));
        _actions.AddChild(new VSeparator());
        _actions.AddChild(new Label { Text = "Order" });
        foreach (int cases in new[] { 1, 5, 10 })
        {
            int n = cases;
            _actions.AddChild(UIRoot.MakeButton(n == 1 ? "1 case" : $"{n} cases", "Buy from the wholesaler at today's cost. It goes straight to your warehouse storage.", () => Order(n)));
        }

        _actions.AddChild(new VSeparator());
        _actions.AddChild(UIRoot.MakeButton("Order to fill all shelves", "Buy just enough cases of every product you have given shelf space to", OrderToFillAll));

        _message = new Label { AutowrapMode = TextServer.AutowrapMode.Off };
        column.AddChild(_message);
    }

    public void Bind(Simulation sim)
    {
        if (_sim is not null) Unsubscribe();
        _sim = sim;
        sim.Stock.WarehouseChanged += MarkDirty;
        sim.Stock.FixtureChanged += MarkDirtyFixture;
        sim.Stock.PriceChanged += MarkDirtyFixture;
        _departments.Clear();
        foreach (DepartmentDef d in sim.Stock.Catalog.Departments) _departments.AddItem($"{d.Name}  ({d.Products.Count})");
        _department = Math.Min(_department, Math.Max(0, _departments.ItemCount - 1));
        if (_departments.ItemCount > 0) _departments.Select(_department);
        _product = -1;
        RebuildRows();
    }

    public override void _ExitTree()
    {
        if (_sim is not null) Unsubscribe();
    }

    private void Unsubscribe()
    {
        _sim.Stock.WarehouseChanged -= MarkDirty;
        _sim.Stock.FixtureChanged -= MarkDirtyFixture;
        _sim.Stock.PriceChanged -= MarkDirtyFixture;
    }

    private void MarkDirty() => _numbersDirty = true;
    private void MarkDirtyFixture(int _) => _numbersDirty = true;

    public void Open()
    {
        Visible = true;
        _message.Text = "";
        RebuildRows();
    }

    /// <summary>Shows a department and selects a product in it (used by other screens and tests).</summary>
    public void Show(int product)
    {
        _department = _sim.Stock.Catalog[product].Department;
        _departments.Select(_department);
        _rangedOnly.SetPressedNoSignal(false);
        _search.Text = "";
        Open();
        if (_rows.TryGetValue(product, out TreeItem? row))
        {
            row.Select(0);
            _tree.ScrollToItem(row);
        }
    }

    public override void _Process(double delta)
    {
        if (!Visible || !_numbersDirty) return;
        _numbersDirty = false;
        foreach ((int product, TreeItem row) in _rows) FillNumbers(row, product);
        RefreshStorage();
        RefreshSelection();
    }

    private void RebuildRows()
    {
        if (_sim is null) return;
        _tree.Clear();
        _rows.Clear();
        ProductCatalog catalog = _sim.Stock.Catalog;
        if (catalog.Departments.Count == 0) return;
        TreeItem root = _tree.CreateItem();
        string filter = _search.Text.Trim();
        foreach (int subgroupIndex in catalog.Departments[_department].Subgroups)
        {
            SubgroupDef subgroup = catalog.Subgroups[subgroupIndex];
            TreeItem? heading = null;
            foreach (int index in subgroup.Products)
            {
                ProductDef p = catalog[index];
                if (_rangedOnly.ButtonPressed && !_sim.Stock.IsRanged(index)) continue;
                if (filter.Length > 0 && !p.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase) && !p.Brand.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                if (heading is null)
                {
                    heading = _tree.CreateItem(root);
                    heading.SetText(ColName, subgroup.Name);
                    heading.SetCustomColor(ColName, new Color("#ffd866"));
                    for (int c = 0; c < 8; c++) heading.SetSelectable(c, false);
                }

                TreeItem row = _tree.CreateItem(heading);
                row.SetMetadata(ColName, index);
                row.SetText(ColName, p.DisplayName + (p.AgeRestricted ? "  (18+)" : ""));
                if (GameRoot.Instance.Assets.Packaging.PictureOf(index) is { } picture)
                {
                    row.SetIcon(ColName, picture);
                    row.SetIconMaxWidth(ColName, 30);
                }

                row.SetText(ColBrand, p.Brand);
                row.SetText(ColCase, p.CaseSize.ToString());
                for (int c = ColCost; c <= ColCase; c++) row.SetTextAlignment(c, HorizontalAlignment.Right);
                FillNumbers(row, index);
                _rows[index] = row;
            }
        }

        if (_product >= 0 && _rows.TryGetValue(_product, out TreeItem? keep)) keep.Select(0);
        else _product = -1;
        _numbersDirty = false;
        RefreshStorage();
        RefreshSelection();
    }

    private void FillNumbers(TreeItem row, int product)
    {
        StoreStock stock = _sim.Stock;
        row.SetText(ColCost, Finance.FormatPrice(stock.CostPrice(product)));
        row.SetText(ColPrice, Finance.FormatPrice(stock.RetailPrice(product)));
        double margin = stock.Margin(product);
        row.SetText(ColMargin, $"{margin * 100:0}%");
        row.SetCustomColor(ColMargin, margin < 0 ? new Color("#ff7b6b") : margin < 0.15 ? new Color("#ffd866") : new Color("#c8f0c8"));
        int capacity = stock.ShelfCapacity(product);
        row.SetText(ColShelf, capacity > 0 ? $"{stock.ShelfUnits(product)} / {capacity}" : "–");
        row.SetCustomColor(ColShelf, capacity > 0 && stock.ShelfUnits(product) == 0 ? new Color("#ff7b6b") : new Color(1, 1, 1, 0.9f));
        row.SetText(ColWarehouse, stock.WarehouseUnits(product).ToString());
    }

    private void RefreshStorage()
    {
        StoreStock s = _sim.Stock;
        _storage.Text = $"Warehouse storage (cases):  ambient {s.StorageUsedCases(TemperatureClass.Ambient)}/{s.StorageCapacityCases(TemperatureClass.Ambient)}" +
                        $"   chilled {s.StorageUsedCases(TemperatureClass.Chilled)}/{s.StorageCapacityCases(TemperatureClass.Chilled)}" +
                        $"   frozen {s.StorageUsedCases(TemperatureClass.Frozen)}/{s.StorageCapacityCases(TemperatureClass.Frozen)}";
    }

    private void OnRowSelected()
    {
        TreeItem? item = _tree.GetSelected();
        _product = item is null || item.GetMetadata(ColName).VariantType != Variant.Type.Int ? -1 : item.GetMetadata(ColName).AsInt32();
        RefreshSelection();
    }

    private void RefreshSelection()
    {
        if (_product < 0)
        {
            _selected.Text = "Select a product";
            _price.Editable = false;
            return;
        }

        ProductDef p = _sim.Stock.Catalog[_product];
        _selected.Text = p.DisplayName;
        _selected.TooltipText = $"{p.DisplayName}\nBarcode {p.Barcode}\nRecommended price {Finance.FormatPrice(p.RrpPence)}\nShelf life {p.ShelfLifeDays} days\n" +
                                $"Pack {p.WidthMm} × {p.HeightMm} × {p.DepthMm} mm\nA case of {p.CaseSize} costs {Finance.FormatPrice(_sim.Stock.OrderCost(_product, 1))}";
        _price.Editable = true;
        _price.SetValueNoSignal(_sim.Stock.RetailPrice(_product) / 100.0);
    }

    private void OnPriceEdited(double value)
    {
        if (_product >= 0) _sim.Stock.SetRetailPrice(_product, (long)Math.Round(value * 100.0));
    }

    private void Order(int cases)
    {
        if (_product < 0)
        {
            Say("Select a product first", true);
            return;
        }

        long cost = _sim.Stock.OrderCost(_product, cases);
        StockResult r = _sim.Stock.OrderCases(_product, cases);
        if (r.Ok) Say($"Ordered {cases} {(cases == 1 ? "case" : "cases")} of {_sim.Stock.Catalog[_product].DisplayName} for {Finance.FormatPrice(cost)}{Arrival(_product)}", false);
        else Say(r.Message, true);
    }

    private void OrderToFillAll()
    {
        (int cases, long cost, StockError problem) = _sim.Stock.OrderToFill();
        Say(Describe(cases, cost, problem), cases == 0 && problem != StockError.None);
    }

    /// <summary>Who is bringing an order just placed, and when.</summary>
    private string Arrival(int product)
    {
        MarketSystem m = _sim.Market;
        if (m.InstantDeliveries) return "";
        SupplierDef supplier = SupplierDef.All[m.EffectiveSupplier(_sim.Stock.Catalog[product].Department)];
        return $", from {supplier.Name} ({supplier.LeadText.ToLowerInvariant()})";
    }

    /// <summary>One sentence for the result of an order-to-fill, shared with the shelf panel.</summary>
    public static string Describe(int cases, long cost, StockError problem)
    {
        string text = cases > 0 ? $"Ordered {cases} {(cases == 1 ? "case" : "cases")} for {Finance.FormatPrice(cost)}. See Market, Deliveries for when they arrive." : "Nothing was ordered.";
        if (problem != StockError.None) text += $" Some could not be ordered: {new StockResult(problem).Message.ToLowerInvariant()}.";
        else if (cases == 0) text += " The shelves, the warehouse and what is on order already cover it.";
        return text;
    }

    private void Say(string text, bool isError)
    {
        _message.Text = text;
        _message.AddThemeColorOverride("font_color", isError ? new Color("#ff7b6b") : new Color("#c8f0c8"));
    }
}
