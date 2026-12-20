using System;
using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Assets;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Products;
using SupermarketTycoon.Core.Stock;

namespace SupermarketTycoon.UI;

/// <summary>
/// The shelf planner, shown while one shelf unit, chiller or freezer is selected. Each shelf lists the
/// products on it with their facings and stock, and products can be added, widened, narrowed or removed.
/// </summary>
public partial class FixturePanel : PanelContainer
{
    private Simulation _sim = null!;
    private AssetRegistry _assets = null!;
    private Label _title = null!;
    private Label _subtitle = null!;
    private VBoxContainer _shelves = null!;
    private OptionButton _fillDepartment = null!;
    private OptionButton _fillSubgroup = null!;
    private Label _message = null!;
    private PopupPanel _picker = null!;
    private OptionButton _pickerDepartment = null!;
    private LineEdit _pickerSearch = null!;
    private ItemList _pickerList = null!;
    private readonly List<int> _pickerProducts = new();
    private readonly List<int> _departments = new();
    private int _pickerShelf;
    private int _objectId;
    private bool _dirty;

    /// <summary>The fixture being planned, or 0 when the panel is closed.</summary>
    public int ObjectId => Visible ? _objectId : 0;

    public void Setup(AssetRegistry assets)
    {
        _assets = assets;
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.RightWide);
        OffsetTop = 96;
        OffsetBottom = -44;
        OffsetLeft = -430;
        OffsetRight = -8;
        GrowHorizontal = GrowDirection.Begin;

        AddThemeStyleboxOverride("panel", UIRoot.SolidPanel());

        MarginContainer margin = UIRoot.Margin(10, 8);
        AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        margin.AddChild(column);

        _title = new Label();
        _title.AddThemeFontSizeOverride("font_size", 18);
        column.AddChild(_title);
        _subtitle = new Label { Modulate = new Color(1, 1, 1, 0.75f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        column.AddChild(_subtitle);

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(scroll);
        _shelves = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _shelves.AddThemeConstantOverride("separation", 3);
        scroll.AddChild(_shelves);

        column.AddChild(new HSeparator());
        var fill = new HBoxContainer();
        column.AddChild(fill);
        _fillDepartment = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None, ClipText = true, FitToLongestItem = false, TooltipText = "Department to fill the empty shelves from" };
        _fillDepartment.ItemSelected += _ => FillSubgroupOptions();
        fill.AddChild(_fillDepartment);
        _fillSubgroup = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None, ClipText = true, FitToLongestItem = false };
        fill.AddChild(_fillSubgroup);
        fill.AddChild(UIRoot.MakeButton("Fill empty shelves", "Plan every empty shelf with the best sellers of this department that fit", AutoFill));

        var actions = new HBoxContainer();
        column.AddChild(actions);
        actions.AddChild(UIRoot.MakeButton("Order stock", "Buy just enough cases to fill these shelves", OrderStock));
        actions.AddChild(UIRoot.MakeButton("Restock", "Fill these shelves from the warehouse", Restock));
        actions.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        actions.AddChild(UIRoot.MakeButton("Clear shelves", "Take every product off this unit. The stock goes back to the warehouse.", () =>
        {
            _sim.Stock.ClearFixture(_objectId);
            Say("", false);
        }));

        _message = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        column.AddChild(_message);

        BuildPicker();
    }

    public void Bind(Simulation sim)
    {
        if (_sim is not null) _sim.Stock.FixtureChanged -= OnFixtureChanged;
        _sim = sim;
        _sim.Stock.FixtureChanged += OnFixtureChanged;
        Visible = false;
        _objectId = 0;
    }

    public override void _ExitTree()
    {
        if (_sim is not null) _sim.Stock.FixtureChanged -= OnFixtureChanged;
    }

    private void OnFixtureChanged(int objectId)
    {
        if (objectId == _objectId) _dirty = true;
    }

    /// <summary>Shows the planner for an object, or hides it when the object holds no products (or id is 0).</summary>
    public void ShowFor(int objectId)
    {
        bool stockable = objectId != 0 && _sim.Building.Objects.TryGetValue(objectId, out PlacedObject? obj) && _sim.Building.DefOf(obj).IsStockable;
        if (!stockable)
        {
            if (Visible) _picker.Hide();
            Visible = false;
            _objectId = 0;
            return;
        }

        if (Visible && objectId == _objectId) return;
        _objectId = objectId;
        Visible = true;
        Say("", false);
        FillDepartmentOptions();
        Rebuild();
    }

    public override void _Process(double delta)
    {
        if (!Visible || !_dirty) return;
        Rebuild();
    }

    private EquipmentDef Def => _sim.Building.DefOf(_sim.Building.Objects[_objectId]);

    private void Rebuild()
    {
        _dirty = false;
        if (!_sim.Building.Objects.ContainsKey(_objectId))
        {
            ShowFor(0);
            return;
        }

        EquipmentDef def = Def;
        StoreStock stock = _sim.Stock;
        ProductCatalog catalog = stock.Catalog;
        _title.Text = def.DisplayName;
        string kind = def.Temperature switch { TemperatureClass.Chilled => "Chilled", TemperatureClass.Frozen => "Frozen", _ => "Ambient" };
        _subtitle.Text = def.AllowedDepartments.Count > 0
            ? $"{kind} display for {DepartmentNames(def)} only. Shelf width {def.ShelfWidthM:0.00} m."
            : $"{(def.Temperature == TemperatureClass.Chilled ? "Chilled and ambient" : kind)} products. Shelf width {def.ShelfWidthM:0.00} m.";

        foreach (Node child in _shelves.GetChildren())
        {
            _shelves.RemoveChild(child);
            child.QueueFree();
        }

        FixtureStock? fixture = stock.FixtureOf(_objectId);
        int levels = def.Shelves.Count;
        for (int side = 0; side < (def.DoubleSided ? 2 : 1); side++)
        {
            if (def.DoubleSided)
            {
                var sideLabel = new Label { Text = side == 0 ? "Front" : "Back" };
                sideLabel.AddThemeColorOverride("font_color", new Color("#ffd866"));
                _shelves.AddChild(sideLabel);
            }

            for (int level = levels - 1; level >= 0; level--)
            {
                int shelf = side * levels + level;
                int usedMm = fixture is null ? 0 : stock.UsedWidthMm(fixture, shelf);
                var header = new HBoxContainer();
                string name = levels == 1 ? "Display" : level == 0 ? "Bottom shelf" : level == levels - 1 ? "Top shelf" : $"Shelf {level + 1}";
                header.AddChild(new Label
                {
                    Text = $"{name}   {usedMm / (def.ShelfWidthM * 10f):0}% used",
                    Modulate = new Color(1, 1, 1, 0.75f),
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                });
                int captured = shelf;
                header.AddChild(UIRoot.MakeButton("Add product", "Choose a product for this shelf", () => OpenPicker(captured)));
                _shelves.AddChild(header);

                if (fixture is null) continue;
                foreach (ShelfFacing facing in fixture.Shelves[shelf])
                {
                    ProductDef p = catalog[facing.Product];
                    int product = facing.Product;
                    var row = new HBoxContainer();
                    row.AddThemeConstantOverride("separation", 4);
                    row.AddChild(new ColorRect { Color = _assets.ProductColor(product), CustomMinimumSize = new Vector2(10, 18) });
                    row.AddChild(new Label
                    {
                        Text = p.DisplayName,
                        ClipText = true,
                        SizeFlagsHorizontal = SizeFlags.ExpandFill,
                        TooltipText = $"{p.DisplayName}\nSells for {Finance.FormatPrice(stock.RetailPrice(product))}, costs {Finance.FormatPrice(stock.CostPrice(product))}\n{stock.WarehouseUnits(product)} in the warehouse",
                        MouseFilter = MouseFilterEnum.Stop,
                    });
                    var count = new Label { Text = $"{facing.Stock.Total}/{facing.Capacity}", CustomMinimumSize = new Vector2(64, 0), HorizontalAlignment = HorizontalAlignment.Right };
                    if (facing.Stock.Total == 0) count.AddThemeColorOverride("font_color", new Color("#ff7b6b"));
                    row.AddChild(count);
                    row.AddChild(UIRoot.MakeButton("−", "One facing fewer", () => Report(_sim.Stock.RemoveFacings(_objectId, captured, product, 1))));
                    row.AddChild(new Label { Text = facing.Facings.ToString(), TooltipText = "Facings: packs side by side at the front of the shelf" , MouseFilter = MouseFilterEnum.Stop });
                    row.AddChild(UIRoot.MakeButton("+", "One facing more", () => Report(_sim.Stock.Allocate(_objectId, captured, product, 1))));
                    row.AddChild(UIRoot.MakeButton("✕", "Take this product off the shelf", () => Report(_sim.Stock.RemoveFacings(_objectId, captured, product))));
                    _shelves.AddChild(row);
                }
            }
        }
    }

    private string DepartmentNames(EquipmentDef def)
    {
        var names = new List<string>();
        foreach (string id in def.AllowedDepartments)
            if (_sim.Stock.Catalog.TryGetDepartment(id, out int index)) names.Add(_sim.Stock.Catalog.Departments[index].Name);
        return string.Join(", ", names);
    }

    /// <summary>Departments with at least one product this fixture can hold.</summary>
    private void CollectDepartments()
    {
        _departments.Clear();
        EquipmentDef def = Def;
        ProductCatalog catalog = _sim.Stock.Catalog;
        foreach (DepartmentDef d in catalog.Departments)
        {
            if (def.AllowedDepartments.Count > 0 && !Contains(def.AllowedDepartments, d.Id)) continue;
            foreach (int index in d.Products)
            {
                if (!StoreStock.TemperatureSuits(catalog[index], def)) continue;
                _departments.Add(d.Index);
                break;
            }
        }
    }

    private static bool Contains(IReadOnlyList<string> list, string value)
    {
        foreach (string s in list)
            if (s == value) return true;
        return false;
    }

    private void FillDepartmentOptions()
    {
        CollectDepartments();
        _fillDepartment.Clear();
        _pickerDepartment.Clear();
        foreach (int d in _departments)
        {
            _fillDepartment.AddItem(_sim.Stock.Catalog.Departments[d].Name, d);
            _pickerDepartment.AddItem(_sim.Stock.Catalog.Departments[d].Name, d);
        }

        FillSubgroupOptions();
    }

    private void FillSubgroupOptions()
    {
        _fillSubgroup.Clear();
        _fillSubgroup.AddItem("Whole department", 0);
        if (_fillDepartment.ItemCount == 0) return;
        ProductCatalog catalog = _sim.Stock.Catalog;
        foreach (int s in catalog.Departments[_fillDepartment.GetSelectedId()].Subgroups) _fillSubgroup.AddItem(catalog.Subgroups[s].Name, s + 1);
    }

    /// <summary>Chooses what "Fill empty shelves" will use (for other screens and tests).</summary>
    public bool ChooseFill(int department, int subgroup = -1)
    {
        int at = _fillDepartment.GetItemIndex(department);
        if (at < 0) return false;
        _fillDepartment.Select(at);
        FillSubgroupOptions();
        if (subgroup >= 0) _fillSubgroup.Select(_fillSubgroup.GetItemIndex(subgroup + 1));
        return true;
    }

    private void AutoFill()
    {
        if (_fillDepartment.ItemCount == 0)
        {
            Say("No products suit this equipment", true);
            return;
        }

        int placed = _sim.Stock.AutoFill(_objectId, _fillDepartment.GetSelectedId(), _fillSubgroup.GetSelectedId() - 1);
        Say(placed > 0 ? $"Planned {placed} products. Order stock, then restock to fill the shelves." : "No empty shelf could take those products", placed == 0);
    }

    private void OrderStock()
    {
        (int cases, long cost, StockError problem) = _sim.Stock.OrderToFill(new List<int>(_sim.Stock.ProductsOn(_objectId)));
        Say(ProductsWindow.Describe(cases, cost, problem), cases == 0 && problem != StockError.None);
    }

    private void Restock()
    {
        int moved = _sim.Stock.RestockFixture(_objectId);
        Say(moved > 0 ? $"Moved {moved} units from the warehouse to these shelves" : "Nothing to move: the shelves are full or the warehouse has none of these products", moved == 0);
    }

    private void Report(StockResult result) => Say(result.Ok ? "" : result.Message, !result.Ok);

    private void Say(string text, bool isError)
    {
        _message.Text = text;
        _message.AddThemeColorOverride("font_color", isError ? new Color("#ff7b6b") : new Color("#c8f0c8"));
    }

    // ---- product picker ----

    private void BuildPicker()
    {
        _picker = new PopupPanel { Name = "ProductPicker", Size = new Vector2I(420, 460) };
        AddChild(_picker);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        _picker.AddChild(column);
        column.AddChild(new Label { Text = "Add a product to this shelf" });
        _pickerDepartment = new OptionButton { ClipText = true, FitToLongestItem = false };
        _pickerDepartment.ItemSelected += _ => FillPicker();
        column.AddChild(_pickerDepartment);
        _pickerSearch = new LineEdit { PlaceholderText = "Search", ClearButtonEnabled = true };
        _pickerSearch.TextChanged += _ => FillPicker();
        column.AddChild(_pickerSearch);
        _pickerList = new ItemList { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(400, 330) };
        _pickerList.ItemActivated += index => Pick((int)index);
        _pickerList.ItemClicked += (index, _, button) =>
        {
            if (button == (long)MouseButton.Left) Pick((int)index);
        };
        column.AddChild(_pickerList);
    }

    private void OpenPicker(int shelf)
    {
        _pickerShelf = shelf;
        if (_pickerDepartment.ItemCount == 0)
        {
            Say("No products suit this equipment", true);
            return;
        }

        FillPicker();
        Vector2 at = GetGlobalRect().Position + new Vector2(-430, 40);
        _picker.Popup(new Rect2I((Vector2I)at, _picker.Size));
    }

    private void FillPicker()
    {
        _pickerList.Clear();
        _pickerProducts.Clear();
        if (_pickerDepartment.ItemCount == 0) return;
        ProductCatalog catalog = _sim.Stock.Catalog;
        string filter = _pickerSearch.Text.Trim();
        foreach (int index in catalog.Departments[_pickerDepartment.GetSelectedId()].Products)
        {
            ProductDef p = catalog[index];
            if (filter.Length > 0 && !p.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            StockResult fit = _sim.Stock.CanAllocate(_objectId, _pickerShelf, index, 1);
            int at = _pickerList.AddItem($"{p.DisplayName}   {Finance.FormatPrice(_sim.Stock.RetailPrice(index))}");
            _pickerProducts.Add(index);
            if (fit.Ok) continue;
            _pickerList.SetItemDisabled(at, true);
            _pickerList.SetItemTooltip(at, fit.Message);
        }
    }

    private void Pick(int listIndex)
    {
        if (listIndex < 0 || listIndex >= _pickerProducts.Count || _pickerList.IsItemDisabled(listIndex)) return;
        AddProduct(_pickerShelf, _pickerProducts[listIndex]);
        _picker.Hide();
    }

    /// <summary>Gives a product a sensible first block of facings: about 30 cm of shelf, or whatever is left.</summary>
    public StockResult AddProduct(int shelf, int product)
    {
        int free = _sim.Stock.FreeFacings(_objectId, shelf, product);
        int want = Math.Clamp(300 / _sim.Stock.Catalog[product].WidthMm, 1, Math.Max(1, free));
        StockResult result = _sim.Stock.Allocate(_objectId, shelf, product, want);
        Report(result);
        return result;
    }
}
