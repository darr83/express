using System;
using System.Collections.Generic;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;

namespace SupermarketTycoon.Core.Construction;

/// <summary>
/// The only route by which the building is changed during play. Runs construction commands and
/// keeps the undo and redo history.
/// </summary>
public sealed class ConstructionSystem
{
    public const int MaxHistory = 200;

    private readonly BuildingModel _model;
    private readonly LinkedList<IBuildCommand> _undo = new();
    private readonly Stack<IBuildCommand> _redo = new();

    public ConstructionSystem(BuildingModel model) => _model = model;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public string? UndoDescription => _undo.Last?.Value.Description;
    public string? RedoDescription => _redo.Count > 0 ? _redo.Peek().Description : null;

    /// <summary>Raised whenever the undo or redo history changes.</summary>
    public event Action? HistoryChanged;

    /// <summary>Validates and runs a command. On success it becomes the newest undo step.</summary>
    public PlacementResult Execute(IBuildCommand command)
    {
        PlacementResult result = command.Execute(_model);
        if (!result.Ok) return result;

        _undo.AddLast(command);
        if (_undo.Count > MaxHistory) _undo.RemoveFirst();
        _redo.Clear();
        HistoryChanged?.Invoke();
        return result;
    }

    public bool Undo()
    {
        if (_undo.Last is null) return false;
        IBuildCommand command = _undo.Last.Value;
        _undo.RemoveLast();
        command.Undo(_model);
        _redo.Push(command);
        HistoryChanged?.Invoke();
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0) return false;
        IBuildCommand command = _redo.Pop();
        PlacementResult result = command.Execute(_model);
        if (result.Ok) _undo.AddLast(command);
        HistoryChanged?.Invoke();
        return result.Ok;
    }

    public void ClearHistory()
    {
        _undo.Clear();
        _redo.Clear();
        HistoryChanged?.Invoke();
    }

    /// <summary>The wall edges along a straight line between two grid corners (in tile units).</summary>
    /// <remarks>The line follows whichever axis has the longer distance, as when dragging a wall.</remarks>
    public static List<EdgePos> EdgesAlongLine(int x0, int z0, int x1, int z1)
    {
        var edges = new List<EdgePos>();
        if (Math.Abs(x1 - x0) >= Math.Abs(z1 - z0))
        {
            for (int x = Math.Min(x0, x1); x < Math.Max(x0, x1); x++) edges.Add(new EdgePos(x, z0, EdgeAxis.X));
        }
        else
        {
            for (int z = Math.Min(z0, z1); z < Math.Max(z0, z1); z++) edges.Add(new EdgePos(x0, z, EdgeAxis.Z));
        }

        return edges;
    }

    /// <summary>The wall edges around the outline of a rectangle between two grid corners (in tile units).</summary>
    public static List<EdgePos> EdgesAroundRect(int x0, int z0, int x1, int z1)
    {
        int minX = Math.Min(x0, x1), maxX = Math.Max(x0, x1);
        int minZ = Math.Min(z0, z1), maxZ = Math.Max(z0, z1);
        var edges = new List<EdgePos>();
        for (int x = minX; x < maxX; x++)
        {
            edges.Add(new EdgePos(x, minZ, EdgeAxis.X));
            if (maxZ != minZ) edges.Add(new EdgePos(x, maxZ, EdgeAxis.X));
        }

        for (int z = minZ; z < maxZ; z++)
        {
            edges.Add(new EdgePos(minX, z, EdgeAxis.Z));
            if (maxX != minX) edges.Add(new EdgePos(maxX, z, EdgeAxis.Z));
        }

        return edges;
    }
}
