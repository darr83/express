using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Camera;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;

namespace SupermarketTycoon.Views;

/// <summary>
/// Shows the painted zones as a translucent overlay and names each room (with its floor area) on screen.
/// The overlay is visible while a zone tool is in use or when the player switches it on.
/// </summary>
public partial class ZoneView : Node3D
{
    /// <summary>Rooms smaller than this get no label.</summary>
    private const int MinLabelledAreaM2 = 4;

    private readonly List<Label> _labels = new();
    private List<Room> _rooms = new();
    private MultiMeshInstance3D _instance = null!;
    private MultiMesh _multiMesh = null!;
    private CanvasLayer _labelLayer = null!;
    private IsometricCameraRig _camera = null!;
    private BuildingModel? _building;
    private bool _tilesDirty, _roomsDirty;
    private bool _shown, _toolActive;

    /// <summary>Switched on by the player from the top bar.</summary>
    public bool Shown
    {
        get => _shown;
        set
        {
            _shown = value;
            ApplyVisibility();
        }
    }

    /// <summary>True while a zone tool is active, which shows the overlay regardless.</summary>
    public bool ToolActive
    {
        get => _toolActive;
        set
        {
            _toolActive = value;
            ApplyVisibility();
        }
    }

    /// <summary>The rooms of the building, as last worked out.</summary>
    public IReadOnlyList<Room> Rooms => _rooms;

    public static Color ColorOf(ZoneType zone) => zone switch
    {
        ZoneType.SalesFloor => new Color("#3fa7f5"),
        ZoneType.Warehouse => new Color("#f5a23f"),
        ZoneType.StaffOnly => new Color("#b06ff0"),
        ZoneType.Office => new Color("#f06fa8"),
        ZoneType.Toilets => new Color("#4fd8d0"),
        ZoneType.Bakery => new Color("#e8d04a"),
        ZoneType.FreshCounters => new Color("#f0604f"),
        ZoneType.CarPark => new Color("#8a94a6"),
        ZoneType.LoadingYard => new Color("#7a5a3a"),
        _ => new Color(1, 1, 1),
    };

    public override void _Ready()
    {
        _multiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = new PlaneMesh { Size = Vector2.One },
        };
        _instance = new MultiMeshInstance3D
        {
            Name = "ZoneTiles",
            Multimesh = _multiMesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
        };
        AddChild(_instance);
        _labelLayer = new CanvasLayer { Name = "RoomLabels", Layer = 0 };
        AddChild(_labelLayer);
        ApplyVisibility();
    }

    public void Bind(Simulation sim, IsometricCameraRig camera)
    {
        Unsubscribe();
        _camera = camera;
        _building = sim.Building;
        _building.ZoneChanged += OnTilesChanged;
        _building.FloorChanged += OnTilesChanged;
        _building.WallsChanged += OnWallsChanged;
        _tilesDirty = _roomsDirty = true;
    }

    public override void _ExitTree() => Unsubscribe();

    private void Unsubscribe()
    {
        if (_building is null) return;
        _building.ZoneChanged -= OnTilesChanged;
        _building.FloorChanged -= OnTilesChanged;
        _building.WallsChanged -= OnWallsChanged;
    }

    private void OnTilesChanged(TileRect rect) => _tilesDirty = _roomsDirty = true;

    private void OnWallsChanged() => _roomsDirty = true;

    private void ApplyVisibility()
    {
        bool visible = _shown || _toolActive;
        if (_instance is not null) _instance.Visible = visible;
        if (_labelLayer is not null) _labelLayer.Visible = visible;
    }

    public override void _Process(double delta)
    {
        if (_building is null) return;
        if (_roomsDirty)
        {
            _roomsDirty = false;
            _rooms = RoomFinder.Find(_building);
            RebuildLabels();
        }

        if (!_shown && !_toolActive) return;
        if (_tilesDirty)
        {
            _tilesDirty = false;
            RebuildTiles(_building);
        }

        // Labels are ordinary 2D text kept over their room, so they stay readable at any zoom.
        int used = 0;
        foreach (Room room in _rooms)
        {
            if (room.AreaM2 < MinLabelledAreaM2) continue;
            Label label = _labels[used++];
            Vector2 screen = _camera.Camera.UnprojectPosition(new Vector3(room.LabelTile.X + 0.5f, 0f, room.LabelTile.Z + 0.5f));
            label.Position = screen - label.Size * 0.5f;
        }
    }

    private void RebuildTiles(BuildingModel b)
    {
        int count = 0;
        for (int z = 0; z < b.DepthTiles; z++)
            for (int x = 0; x < b.WidthTiles; x++)
                if (b.GetZone(new TilePos(x, z)) != ZoneType.None) count++;
        _multiMesh.InstanceCount = count;
        int i = 0;
        for (int z = 0; z < b.DepthTiles; z++)
        {
            for (int x = 0; x < b.WidthTiles; x++)
            {
                ZoneType zone = b.GetZone(new TilePos(x, z));
                if (zone == ZoneType.None) continue;
                _multiMesh.SetInstanceTransform(i, new Transform3D(Basis.Identity, new Vector3(x + 0.5f, 0.02f, z + 0.5f)));
                _multiMesh.SetInstanceColor(i, new Color(ColorOf(zone).SrgbToLinear(), 0.38f));
                i++;
            }
        }
    }

    private void RebuildLabels()
    {
        int used = 0;
        foreach (Room room in _rooms)
        {
            if (room.AreaM2 < MinLabelledAreaM2) continue;
            if (used == _labels.Count)
            {
                var created = new Label { HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
                created.AddThemeFontSizeOverride("font_size", 15);
                created.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.85f));
                created.AddThemeConstantOverride("outline_size", 5);
                _labelLayer.AddChild(created);
                _labels.Add(created);
            }

            Label label = _labels[used++];
            label.Text = $"{room.Name}\n{room.AreaM2} m²";
            label.ResetSize();
            label.Visible = true;
        }

        for (int i = used; i < _labels.Count; i++) _labels[i].Visible = false;
    }
}
