using System;
using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Assets;
using SupermarketTycoon.Build;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.UI;

/// <summary>
/// The construction menu down the left-hand side. Its categories and items are generated from the
/// content definitions, so new floors, walls, doors and equipment appear here without code changes.
/// </summary>
public partial class BuildMenu : Control
{
    private readonly List<(Button Button, string Key)> _categoryButtons = new();
    private BuildController _build = null!;
    private AssetRegistry _assets = null!;
    private PanelContainer _itemsPanel = null!;
    private VBoxContainer _items = null!;
    private Label _itemsTitle = null!;
    private string? _openCategory;

    public void Setup(BuildController build, AssetRegistry assets)
    {
        _build = build;
        _assets = assets;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var categories = new PanelContainer { Name = "Categories" };
        categories.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
        categories.Position = new Vector2(8, 60);
        AddChild(categories);
        var margin = UIRoot.Margin(8, 8);
        categories.AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 4);
        margin.AddChild(column);

        var heading = new Label { Text = "BUILD", HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(1, 1, 1, 0.6f) };
        column.AddChild(heading);

        AddCategory(column, "select", "Select", "Select, move, rotate and remove things");
        column.AddChild(new HSeparator());
        AddCategory(column, "floors", "Floors", "Lay or remove flooring");
        AddCategory(column, "walls", "Walls", "Build or remove walls");
        AddCategory(column, "doors", "Doors and windows", "Add doors and windows to walls");
        column.AddChild(new HSeparator());

        // One category per kind of equipment that actually has content.
        var seen = new HashSet<BuildCategory>();
        foreach (EquipmentDef def in assets.Core.Equipment.All)
            if (seen.Add(def.Category)) AddCategory(column, $"equipment:{def.Category}", CategoryName(def.Category), $"Place {CategoryName(def.Category).ToLowerInvariant()}");

        _itemsPanel = new PanelContainer { Name = "Items", Visible = false };
        AddChild(_itemsPanel);
        var itemsMargin = UIRoot.Margin(8, 8);
        _itemsPanel.AddChild(itemsMargin);
        var itemsColumn = new VBoxContainer();
        itemsColumn.AddThemeConstantOverride("separation", 4);
        itemsMargin.AddChild(itemsColumn);
        _itemsTitle = new Label { Modulate = new Color(1, 1, 1, 0.6f) };
        itemsColumn.AddChild(_itemsTitle);
        _items = new VBoxContainer();
        _items.AddThemeConstantOverride("separation", 3);
        itemsColumn.AddChild(_items);

        // Line the item list up beside the category column once sizes are known.
        categories.Resized += () => _itemsPanel.Position = categories.Position + new Vector2(categories.Size.X + 6, 0);
    }

    /// <summary>Closes the item list and clears the highlighted category when the tool goes back to Select.</summary>
    public void SyncWithTool()
    {
        if (_build.Tool is SelectTool) OpenCategory(null);
        foreach ((Button button, string key) in _categoryButtons)
            button.ButtonPressed = key == (_openCategory ?? (_build.Tool is SelectTool ? "select" : ""));
    }

    private void AddCategory(VBoxContainer column, string key, string text, string tooltip)
    {
        var button = new Button
        {
            Text = text,
            TooltipText = tooltip,
            ToggleMode = true,
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(130, 34),
        };
        button.Pressed += () =>
        {
            if (key == "select")
            {
                _build.SetTool(new SelectTool());
                return;
            }

            OpenCategory(_openCategory == key ? null : key);
            SyncButtons();
        };
        column.AddChild(button);
        _categoryButtons.Add((button, key));
    }

    private void SyncButtons()
    {
        foreach ((Button button, string key) in _categoryButtons)
            button.ButtonPressed = key == (_openCategory ?? (_build.Tool is SelectTool ? "select" : ""));
    }

    private void OpenCategory(string? key)
    {
        _openCategory = key;
        foreach (Node child in _items.GetChildren()) child.QueueFree();
        _itemsPanel.Visible = key is not null;
        if (key is null) return;

        switch (key)
        {
            case "floors":
                _itemsTitle.Text = "FLOORS";
                for (int i = 0; i < _assets.Core.FloorMaterials.Count; i++)
                {
                    int index = i;
                    AddItem(_assets.Core.FloorMaterials[i].DisplayName, _assets.Core.FloorMaterials[i].Outdoor ? "outdoor" : "indoor", _assets.FloorColor(i), () => new FloorTool(index));
                }

                AddItem("Remove floor", "", null, () => new FloorTool(-1));
                break;

            case "walls":
                _itemsTitle.Text = "WALLS";
                for (int i = 0; i < _assets.Core.WallMaterials.Count; i++)
                {
                    int index = i;
                    AddItem(_assets.Core.WallMaterials[i].DisplayName, $"{GridConstants.WallHeight:0.#} m high", _assets.WallColor(i), () => new WallTool(index));
                }

                AddItem("Remove walls", "", null, () => new WallTool(-1));
                break;

            case "doors":
                _itemsTitle.Text = "DOORS AND WINDOWS";
                for (int i = 0; i < _assets.Core.Openings.Count; i++)
                {
                    int index = i;
                    OpeningDef def = _assets.Core.Openings[i];
                    AddItem(def.DisplayName, $"{def.SpanTiles} m wide", null, () => new OpeningTool(index));
                }

                break;

            default:
                var category = Enum.Parse<BuildCategory>(key["equipment:".Length..]);
                _itemsTitle.Text = CategoryName(category).ToUpperInvariant();
                for (int i = 0; i < _assets.Core.Equipment.Count; i++)
                {
                    EquipmentDef def = _assets.Core.Equipment[i];
                    if (def.Category != category) continue;
                    int index = i;
                    string size = $"{def.WidthCells * GridConstants.CellSize:0.##} × {def.DepthCells * GridConstants.CellSize:0.##} m";
                    AddItem(def.DisplayName, size, null, () => new ObjectTool(index));
                }

                break;
        }
    }

    private void AddItem(string text, string detail, Color? swatch, Func<BuildTool> createTool)
    {
        var button = new Button
        {
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(250, 34),
            Alignment = HorizontalAlignment.Left,
        };
        button.Pressed += () => _build.SetTool(createTool());

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        row.OffsetLeft = 8;
        row.OffsetRight = -8;
        row.AddThemeConstantOverride("separation", 8);
        button.AddChild(row);

        if (swatch is not null)
        {
            row.AddChild(new ColorRect
            {
                Color = swatch.Value,
                CustomMinimumSize = new Vector2(18, 18),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore,
            });
        }

        row.AddChild(new Label { Text = text, SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        row.AddChild(new Label { Text = detail, Modulate = new Color(1, 1, 1, 0.55f), MouseFilter = MouseFilterEnum.Ignore });
        _items.AddChild(button);
    }

    private static string CategoryName(BuildCategory category) => category switch
    {
        BuildCategory.WallsAndStructures => "Walls and structures",
        BuildCategory.DoorsAndWindows => "Doors and windows",
        BuildCategory.DepartmentEquipment => "Department equipment",
        BuildCategory.WarehouseEquipment => "Warehouse",
        BuildCategory.StaffFacilities => "Staff facilities",
        BuildCategory.CustomerFacilities => "Customer facilities",
        _ => category.ToString(),
    };
}
