using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Operations;

namespace SupermarketTycoon.Views;

/// <summary>Hangs a red "out of order" marker over every piece of equipment that has broken down.</summary>
public partial class BreakdownView : Node3D
{
    private readonly Dictionary<int, Node3D> _markers = new();
    private readonly List<int> _gone = new();
    private Simulation? _sim;
    private SphereMesh _mesh = null!;
    private double _time;

    public override void _Ready()
    {
        _mesh = new SphereMesh { Radius = 0.3f, Height = 0.6f, RadialSegments = 12, Rings = 6 };
        _mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            AlbedoColor = new Color("#e5342a"), EmissionEnabled = true, Emission = new Color("#e5342a"), EmissionEnergyMultiplier = 0.8f,
        });
    }

    public void Bind(Simulation sim)
    {
        _sim = sim;
        foreach (Node3D marker in _markers.Values) marker.QueueFree();
        _markers.Clear();
    }

    /// <summary>How many markers are showing (for automated tests).</summary>
    public int Shown => _markers.Count;

    public override void _Process(double delta)
    {
        if (_sim is null) return;
        _time += delta;
        MaintenanceSystem maintenance = _sim.Maintenance;
        _gone.Clear();
        foreach (int id in _markers.Keys)
            if (!maintenance.IsBroken(id) || !_sim.Building.Objects.ContainsKey(id)) _gone.Add(id);
        foreach (int id in _gone)
        {
            _markers[id].QueueFree();
            _markers.Remove(id);
        }

        foreach (Breakdown b in maintenance.Broken.Values)
        {
            if (!_sim.Building.Objects.TryGetValue(b.ObjectId, out PlacedObject? o)) continue;
            CellRect r = _sim.Building.FootprintOf(o);
            const float c = GridConstants.CellSize;
            float bob = 0.08f * Mathf.Sin((float)_time * 4f);
            var at = new Vector3((r.X + r.MaxX) * c / 2f, _sim.Building.DefOf(o).HeightM + 0.55f + bob, (r.Z + r.MaxZ) * c / 2f);
            if (!_markers.TryGetValue(b.ObjectId, out Node3D? marker))
            {
                marker = new Node3D { Name = $"Broken_{b.ObjectId}" };
                marker.AddChild(new MeshInstance3D { Mesh = _mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
                marker.AddChild(new Label3D
                {
                    Text = "Out of order", Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, FixedSize = false,
                    PixelSize = 0.011f, FontSize = 64, OutlineSize = 10, Modulate = new Color("#ffd9d4"), OutlineModulate = new Color("#5a0f0a"),
                    Position = new Vector3(0, 0.75f, 0),
                });
                AddChild(marker);
                _markers[b.ObjectId] = marker;
            }

            marker.Position = at;
        }
    }
}
