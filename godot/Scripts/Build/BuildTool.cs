using Godot;
using SupermarketTycoon.Assets;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Construction;

namespace SupermarketTycoon.Build;

/// <summary>
/// Base class for the construction tools. Exactly one tool is active at a time; the
/// <see cref="BuildController"/> forwards pointer and key input to it.
/// </summary>
public abstract class BuildTool
{
    protected BuildController Controller { get; private set; } = null!;
    protected Simulation Sim => Controller.Sim;
    protected BuildingModel Building => Controller.Sim.Building;
    protected AssetRegistry Assets => Controller.Assets;
    protected PreviewLayer Preview => Controller.Preview;

    /// <summary>Short name shown in the hint bar.</summary>
    public abstract string Title { get; }

    /// <summary>One line describing the controls of this tool.</summary>
    public abstract string Hint { get; }

    internal void Attach(BuildController controller) => Controller = controller;

    public virtual void Activate()
    {
    }

    public virtual void Deactivate()
    {
    }

    /// <summary>The pointer moved. <paramref name="ground"/> is the point under it on the ground, if any.</summary>
    public virtual void PointerMoved(Vector3? ground, Vector2 screen)
    {
    }

    public virtual void PrimaryPressed(Vector3? ground, Vector2 screen)
    {
    }

    public virtual void PrimaryReleased(Vector3? ground, Vector2 screen)
    {
    }

    public virtual void Rotate()
    {
    }

    public virtual void Delete()
    {
    }

    public virtual void Duplicate()
    {
    }

    /// <summary>Copies what is selected to the clipboard, if the tool has a selection.</summary>
    public virtual void Copy()
    {
    }

    /// <summary>Cancels whatever is in progress. Returns false if there was nothing to cancel.</summary>
    public virtual bool Cancel() => false;

    /// <summary>The simulation changed under the tool (undo, redo, load): drop anything that may be stale.</summary>
    public virtual void Refresh()
    {
    }

    /// <summary>Runs a command and reports a failure to the player. Returns true on success.</summary>
    protected bool Run(IBuildCommand command)
    {
        PlacementResult result = Sim.Construction.Execute(command);
        long cost = Sim.Construction.LastCostPence;
        if (!result.Ok) Controller.ShowMessage(result.Message, isError: true);
        else if (cost > 0) Controller.ShowMessage($"Paid {Core.Economy.Finance.Format(cost)}");
        else if (cost < 0) Controller.ShowMessage($"Sold for {Core.Economy.Finance.Format(-cost)}");
        return result.Ok;
    }
}
