using System;
using Godot;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Navigation;

namespace SupermarketTycoon.Views;

/// <summary>
/// Draws the delivery lorry beside the plot while it is unloading, and the cases waiting at the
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
            if (lorry && !_lorry.Visible) PlaceLorry(cell!.Value);
            _lorry.Visible = lorry;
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
        const float gap = 2.0f, halfLength = 4.0f;
        if (nearest == toLowX || nearest == toHighX)
        {
            // Parked along Z: the model's length already runs that way.
            float px = nearest == toLowX ? -gap : w + gap;
            _lorry.Position = new Vector3(px, 0, Mathf.Clamp(z, halfLength, d - halfLength));
            _lorry.Rotation = Vector3.Zero;
        }
        else
        {
            float pz = nearest == toLowZ ? -gap : d + gap;
            _lorry.Position = new Vector3(Mathf.Clamp(x, halfLength, w - halfLength), 0, pz);
            _lorry.Rotation = new Vector3(0, Mathf.Pi / 2, 0);
        }
    }
}
