using System;
using Godot;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Navigation;

namespace SupermarketTycoon.Views;

/// <summary>
/// Draws the delivery lorry, which drives up beside the plot, unloads and drives away, and the cases waiting at the
/// delivery point until somebody puts them away.
/// </summary>
public partial class DeliveryView : Node3D
{
    private const string LorryScene = "res://Scenes/Vehicles/delivery_lorry.tscn";
    private const int MaxBoxes = 48;
    private const int UnitsPerBox = 48;
    private const float BoxSize = 0.36f;

    private Simulation? _sim;
    private Node3D? _lorry;
    private MultiMeshInstance3D _boxes = null!;
    private int _shownBoxes = -1;
    private Vector3 _pileAt;

    private const float DriveLength = 90f;
    private Vector3 _stopAt, _heading = Vector3.Forward;
    private float _drive = DriveLength;
    private bool _parked, _firstLook = true;

    public override void _Ready()
    {
        if (ResourceLoader.Exists(LorryScene))
        {
            _lorry = ResourceLoader.Load<PackedScene>(LorryScene).Instantiate<Node3D>();
            _lorry.Visible = false;
            AddChild(_lorry);
        }

        var material = new StandardMaterial3D { AlbedoColor = new Color("#a88458"), Roughness = 0.9f };
        var mesh = new BoxMesh { Size = new Vector3(BoxSize, BoxSize * 0.8f, BoxSize), Material = material };
        _boxes = new MultiMeshInstance3D
        {
            Name = "GoodsIn",
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = MaxBoxes, VisibleInstanceCount = 0 },
        };
        AddChild(_boxes);
    }

    public void Bind(Simulation sim)
    {
        _sim = sim;
        _shownBoxes = -1;
        _parked = false;
        _firstLook = true;
        _drive = DriveLength;
    }

    /// <summary>True while the lorry is drawn (for automated tests).</summary>
    public bool LorryShown => _lorry is { Visible: true };

    /// <summary>Cases drawn at the delivery point.</summary>
    public int BoxesShown => Math.Max(0, _shownBoxes);

    public override void _Process(double delta)
    {
        if (_sim is null) return;
        NavCell? cell = _sim.Staff.DeliveryCell;
        bool lorry = _sim.Market.LorryPresent && cell is not null;
        if (_lorry is not null)
        {
            if (lorry && !_parked)
            {
                PlaceLorry(cell!.Value);
                _parked = true;
                // A game that is loaded, or a clock that has jumped, with a lorry already there: it is simply parked.
                _drive = _firstLook ? 0f : -DriveLength;
            }
            else if (!lorry) _parked = false;

            _firstLook = false;
            // It keeps its own pace, a little quicker when time is, and waits when the clock is stopped.
            float pace = _sim.Clock.Speed == 0 ? 0f : 1f + 0.4f * (_sim.Clock.Speed - 1);
            float left = _parked ? -_drive : DriveLength - _drive;
            float speed = _parked ? Mathf.Clamp(left * 1.1f, 0.6f, 13f) : Mathf.Clamp(_drive * 0.9f + 1f, 1f, 13f);
            if (left > 0f) _drive = Mathf.Min(_drive + speed * pace * (float)delta, _parked ? 0f : DriveLength);
            _lorry.Visible = _parked || _drive > -DriveLength && _drive < DriveLength;
            _lorry.Position = _stopAt + _heading * _drive;
        }

        int units = _sim.Stock.TotalGoodsInUnits;
        int boxes = cell is null || units == 0 ? 0 : Math.Min(MaxBoxes, (units + UnitsPerBox - 1) / UnitsPerBox);
        (float cx, float cz) = cell?.Centre ?? (0f, 0f);
        var at = new Vector3(cx, 0, cz);
        if (boxes == _shownBoxes && at == _pileAt) return;
        _shownBoxes = boxes;
        _pileAt = at;
        MultiMesh multi = _boxes.Multimesh;
        multi.VisibleInstanceCount = boxes;
        // Stacks of four on a 2 x 2 footprint, spreading into a row along X as the pile grows.
        for (int i = 0; i < boxes; i++)
        {
            int stack = i / 4, level = i % 4;
            float x = at.X - 0.19f + (stack % 2) * 0.38f + (stack / 4) * 0.8f;
            float z = at.Z - 0.19f + (stack / 2 % 2) * 0.38f;
            multi.SetInstanceTransform(i, new Transform3D(Basis.Identity, new Vector3(x, BoxSize * 0.4f + level * BoxSize * 0.8f, z)));
        }
    }

    /// <summary>Parks the lorry just outside the plot, alongside the edge nearest the delivery point.</summary>
    private void PlaceLorry(NavCell cell)
    {
        if (_lorry is null || _sim is null) return;
        (float x, float z) = cell.Centre;
        float w = _sim.Building.WidthTiles, d = _sim.Building.DepthTiles;
        float toLowX = x, toHighX = w - x, toLowZ = z, toHighZ = d - z;
        float nearest = Mathf.Min(Mathf.Min(toLowX, toHighX), Mathf.Min(toLowZ, toHighZ));
        const float gap = NeighbourhoodView.NearLane, halfLength = 4.0f;
        // Traffic keeps left, so the lane beside the plot runs clockwise round it. The model faces along -Z.
        if (nearest == toLowX || nearest == toHighX)
        {
            bool low = nearest == toLowX;
            _stopAt = new Vector3(low ? -gap : w + gap, 0, Mathf.Clamp(z, halfLength, d - halfLength));
            _heading = low ? new Vector3(0, 0, 1) : new Vector3(0, 0, -1);
        }
        else
        {
            bool low = nearest == toLowZ;
            _stopAt = new Vector3(Mathf.Clamp(x, halfLength, w - halfLength), 0, low ? -gap : d + gap);
            _heading = low ? new Vector3(-1, 0, 0) : new Vector3(1, 0, 0);
        }

        _lorry.Position = _stopAt;
        _lorry.Rotation = new Vector3(0, Mathf.Atan2(-_heading.X, -_heading.Z), 0);
    }
}
