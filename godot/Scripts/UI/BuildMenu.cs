using System;
using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Assets;
using SupermarketTycoon.Build;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Persistence;
using SupermarketTycoon.Views;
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
    private PanelContainer _categories = null!;
    private ScrollContainer _categoryScroll = null!, _itemScroll = null!;
    private string? _openCategory;
    private ThumbnailRenderer _thumbnails = null!;
    private UIRoot _ui = null!;

    public void Setup(BuildController build, AssetRegistry assets, ThumbnailRenderer thumbnails, UIRoot ui)
    {
        _build = build;
        _assets = assets;
        _thumbnails = thumbnails;
        _ui = ui;
        for (int i = 0; i < assets.Core.Equipment.Count; i++) thumbnails.Request(assets.Equipment(i).Scene);
        for (int i = 0; i < assets.Core.Openings.Count; i++) thumbnails.Request(assets.Opening(i).Scene);
        thumbnails.Updated += () =>
        {
            if (_openCategory is not null) OpenCategory(_openCategory);
        };
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        PanelContainer categories = _categories = new PanelContainer { Name = "Categories" };
        categories.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
        categories.Position = new Vector2(8, 96);
        AddChild(categories);
        var margin = UIRoot.Margin(8, 8);
        categories.AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 4);
        margin.AddChild(_categoryScroll = Scroller(column));

        var heading = new Label { Text = "BUILD", HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(1, 1, 1, 0.6f) };
        column.AddChild(heading);

        AddCategory(column, "select", "Select", "Select, move, rotate and remove things");
        column.AddChild(new HSeparator());
        AddCategory(column, "floors", "Floors", "Lay or remove flooring");
        AddCategory(column, "walls", "Walls", "Build or remove walls");
        AddCategory(column, "paint", "Paint walls", "Give one side of a wall a different finish");
        AddCategory(column, "doors", "Doors and windows", "Add doors and windows to walls");
        AddCategory(column, "zones", "Zones", "Mark what each area is for");
        AddCategory(column, "blueprints", "Blueprints", "Save part of a store and build it again anywhere");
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
        itemsColumn.AddChild(_itemScroll = Scroller(_items));

    }

    /// <summary>Fits both columns between the bars at the top and bottom; they scroll if there is not enough height.</summary>
    public void Fit(float top, float bottom)
    {
        _categories.Position = new Vector2(8, top);
        Limit(_categoryScroll, bottom - top - 18);
        Limit(_itemScroll, bottom - top - 50);
        _categories.ResetSize();
        _itemsPanel.ResetSize();
        _itemsPanel.Position = _categories.Position + new Vector2(_categories.Size.X + 6, 0);
    }

    private static void Limit(ScrollContainer scroll, float height)
    {
        Vector2 wanted = scroll.GetChild<Control>(0).GetCombinedMinimumSize();
        bool tooTall = wanted.Y > height;
        scroll.CustomMinimumSize = new Vector2(wanted.X + (tooTall ? 12 : 0), Mathf.Max(60, Mathf.Min(wanted.Y, height)));
    }

    private static ScrollContainer Scroller(Control content)
    {
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        content.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(content);
        return scroll;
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
                    AddItem(_assets.Core.FloorMaterials[i].DisplayName, $"{(_assets.Core.FloorMaterials[i].Outdoor ? "outdoor" : "indoor")}  {Core.Economy.Finance.Format(_assets.Core.FloorMaterials[i].CostPencePerTile)}/m²", _assets.FloorColor(i), () => new FloorTool(index));
                }

                AddItem("Remove floor", "", null, () => new FloorTool(-1));
                break;

            case "walls":
                _itemsTitle.Text = "WALLS";
                for (int i = 0; i < _assets.Core.WallMaterials.Count; i++)
                {
                    int index = i;
                    AddItem(_assets.Core.WallMaterials[i].DisplayName, $"{Core.Economy.Finance.Format(_assets.Core.WallMaterials[i].CostPencePerSegment)}/m", _assets.WallColor(i), () => new WallTool(index));
                }

                AddItem("Remove walls", "", null, () => new WallTool(-1));
                break;

            case "paint":
                _itemsTitle.Text = "PAINT ONE SIDE OF A WALL";
                for (int i = 0; i < _assets.Core.WallMaterials.Count; i++)
                {
                    int index = i;
                    AddItem(_assets.Core.WallMaterials[i].DisplayName, "", _assets.WallColor(i), () => new WallPaintTool(index));
                }

                break;

            case "zones":
                _itemsTitle.Text = "ZONES";
                foreach (ZoneType zone in ZoneInfo.All)
                {
                    ZoneType captured = zone;
                    AddItem(ZoneInfo.Name(zone), "", ZoneView.ColorOf(zone), () => new ZoneTool(captured));
                }

                AddItem("Clear zone", "", null, () => new ZoneTool(ZoneType.None));
                break;

            case "blueprints":
                _itemsTitle.Text = "BLUEPRINTS";
                AddItem("Save an area as a blueprint", "", null, () => new BlueprintCaptureTool(OnBlueprintCaptured));
                foreach (Blueprint blueprint in BlueprintService.List())
                {
                    Blueprint captured = blueprint;
                    AddItem(blueprint.Name, $"{blueprint.Width} × {blueprint.Depth} m", null, () => new BlueprintTool(captured), null,
                        () => _ui.Confirm($"Delete the blueprint '{captured.Name}'?", () =>
                        {
                            BlueprintService.Delete(captured.Name);
                            if (_openCategory == "blueprints") OpenCategory("blueprints");
                        }));
                }

                break;

            case "doors":
                _itemsTitle.Text = "DOORS AND WINDOWS";
                for (int i = 0; i < _assets.Core.Openings.Count; i++)
                {
                    int index = i;
                    OpeningDef def = _assets.Core.Openings[i];
                    AddItem(def.DisplayName, $"{def.SpanTiles} m  {Core.Economy.Finance.Format(def.CostPence)}", null, () => new OpeningTool(index), _thumbnails.Get(_assets.Opening(i).Scene));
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
                    AddItem(def.DisplayName, $"{size}  {Core.Economy.Finance.Format(def.CostPence)}", null, () => new ObjectTool(index), _thumbnails.Get(_assets.Equipment(i).Scene));
                }

                break;
        }
    }

    private void OnBlueprintCaptured(Blueprint blueprint)
    {
        _ui.PromptText("Name this blueprint", "", name =>
        {
            blueprint.Name = name;
            string? error = BlueprintService.Save(blueprint);
            if (error is not null)
            {
                _ui.Notify(error);
                return;
            }

            _build.SetTool(new SelectTool());
            OpenCategory("blueprints");
            SyncButtons();
            _build.ShowMessage($"Saved the blueprint '{name}'");
        });
    }

    private void AddItem(string text, string detail, Color? swatch, Func<BuildTool> createTool, Texture2D? icon = null, Action? onDelete = null)
    {
        var button = new Button
        {
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(270, icon is null ? 34 : 46),
            Alignment = HorizontalAlignment.Left,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        button.Pressed += () => _build.SetTool(createTool());

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        row.OffsetLeft = 8;
        row.OffsetRight = -8;
        row.AddThemeConstantOverride("separation", 8);
        button.AddChild(row);

        if (icon is not null)
        {
            row.AddChild(new TextureRect
            {
                Texture = icon,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(42, 42),
                MouseFilter = MouseFilterEnum.Ignore,
            });
        }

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
        // Wide enough for its own text; the list then stretches every row to the widest.
        // (Measured a frame later, once the labels are in the tree and know their fonts.)
        float height = button.CustomMinimumSize.Y;
        Callable.From(() =>
        {
            if (IsInstanceValid(button)) button.CustomMinimumSize = new Vector2(Mathf.Max(270f, row.GetCombinedMinimumSize().X + 20f), height);
        }).CallDeferred();
        if (onDelete is null)
        {
            _items.AddChild(button);
            return;
        }

        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 3);
        line.AddChild(button);
        line.AddChild(UIRoot.MakeButton("×", $"Delete '{text}'", onDelete));
        _items.AddChild(line);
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
