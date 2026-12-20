using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Common;

namespace SupermarketTycoon.Build;

/// <summary>
/// Buys more land: point beyond one side of the plot and click to add a strip along that side.
/// </summary>
public sealed class ExpandPlotTool : BuildTool
{
    /// <summary>Depth in metres of the strip added by one click.</summary>
    public const int StepTiles = 8;

    private (int LowX, int HighX, int LowZ, int HighZ)? _side;

    public override string Title => "Expand plot";
    public override string Hint => $"Point at a side of the plot and click to add {StepTiles} m of land there. This clears the undo history.";

    public override void PointerMoved(Vector3? ground, Vector2 screen)
    {
        _side = ground is null ? null : SideNear(ground.Value);
        Draw();
    }

    public override void PrimaryPressed(Vector3? ground, Vector2 screen)
    {
        if (ground is null) return;
        (int lowX, int highX, int lowZ, int highZ) = SideNear(ground.Value);
        // On success the simulation is replaced and the controller switches back to the Select tool,
        // so nothing more may be done here.
        string? error = GameRoot.Instance.ExpandPlot(lowX, highX, lowZ, highZ);
        if (error is not null) Controller.ShowMessage(error, isError: true);
    }

    /// <summary>Which side of the plot a point is nearest to, as the metres to add on each side.</summary>
    private (int LowX, int HighX, int LowZ, int HighZ) SideNear(Vector3 ground)
    {
        float lowX = ground.X, highX = Building.WidthTiles - ground.X;
        float lowZ = ground.Z, highZ = Building.DepthTiles - ground.Z;
        float nearest = Mathf.Min(Mathf.Min(lowX, highX), Mathf.Min(lowZ, highZ));
        if (nearest == lowX) return (StepTiles, 0, 0, 0);
        if (nearest == highX) return (0, StepTiles, 0, 0);
        if (nearest == lowZ) return (0, 0, StepTiles, 0);
        return (0, 0, 0, StepTiles);
    }

    private void Draw()
    {
        Preview.Clear();
        if (_side is null) return;
        (int lowX, int highX, int lowZ, int highZ) = _side.Value;
        int w = Building.WidthTiles, d = Building.DepthTiles;
        TileRect strip =
            lowX > 0 ? new TileRect(-lowX, 0, lowX, d) :
            highX > 0 ? new TileRect(w, 0, highX, d) :
            lowZ > 0 ? new TileRect(0, -lowZ, w, lowZ) :
            new TileRect(0, d, w, highZ);
        bool fits = w + lowX + highX <= Simulation.MaxPlotSide && d + lowZ + highZ <= Simulation.MaxPlotSide;
        Preview.ShowRect(strip.ToCells(), fits ? PreviewLayer.Valid : PreviewLayer.Invalid, 0.4f);
        if (fits) Controller.ShowMessage($"New plot size {w + lowX + highX} × {d + lowZ + highZ} m");
        else Controller.ShowMessage($"The plot cannot be more than {Simulation.MaxPlotSide} m long", isError: true);
    }
}
