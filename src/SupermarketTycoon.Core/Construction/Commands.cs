using System;
using System.Collections.Generic;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Core.Construction;

/// <summary>
/// A reversible change to the building. <see cref="Execute"/> validates first and either applies the whole
/// change or leaves the model untouched. Executing again after <see cref="Undo"/> redoes the change.
/// </summary>
public interface IBuildCommand
{
    string Description { get; }
    PlacementResult Execute(BuildingModel model);
    void Undo(BuildingModel model);
}

/// <summary>Lays one floor material over a rectangle of tiles, or removes the floor.</summary>
public sealed class PaintFloorCommand : IBuildCommand
{
    private readonly TileRect _requested;
    private readonly int _materialIndex;
    private TileRect _rect;
    private int[]? _previous;

    /// <param name="materialIndex">Index into the floor material table, or -1 to remove the floor.</param>
    public PaintFloorCommand(TileRect rect, int materialIndex)
    {
        _requested = rect;
        _materialIndex = materialIndex;
    }

    public string Description => _materialIndex < 0 ? "Remove floor" : "Lay floor";

    /// <summary>Number of tiles that were actually changed by the last execution.</summary>
    public int ChangedTiles { get; private set; }

    public PlacementResult Execute(BuildingModel model)
    {
        if (_materialIndex >= model.Registry.FloorMaterials.Count) return PlacementError.UnknownItem;
        _rect = _requested.Intersection(model.PlotTiles);
        if (_rect.IsEmpty) return PlacementError.OutsidePlot;

        var previous = new int[_rect.W * _rect.D];
        int changed = 0;
        bool blocked = false;
        for (int z = 0; z < _rect.D; z++)
        {
            for (int x = 0; x < _rect.W; x++)
            {
                var t = new TilePos(_rect.X + x, _rect.Z + z);
                int old = model.GetFloor(t);
                previous[z * _rect.W + x] = old;
                if (old == _materialIndex) continue;
                if (_materialIndex < 0 && !PlacementValidator.CanRemoveFloor(model, t).Ok)
                {
                    blocked = true;
                    continue;
                }

                changed++;
            }
        }

        if (changed == 0) return blocked ? PlacementError.ObjectNeedsThisFloor : PlacementError.NothingToDo;

        for (int z = 0; z < _rect.D; z++)
        {
            for (int x = 0; x < _rect.W; x++)
            {
                var t = new TilePos(_rect.X + x, _rect.Z + z);
                if (_materialIndex < 0 && !PlacementValidator.CanRemoveFloor(model, t).Ok) continue;
                model.SetFloorRaw(t, _materialIndex);
            }
        }

        _previous = previous;
        ChangedTiles = changed;
        model.NotifyFloorChanged(_rect);
        return PlacementResult.Success;
    }

    public void Undo(BuildingModel model)
    {
        if (_previous is null) return;
        for (int z = 0; z < _rect.D; z++)
            for (int x = 0; x < _rect.W; x++)
                model.SetFloorRaw(new TilePos(_rect.X + x, _rect.Z + z), _previous[z * _rect.W + x]);
        model.NotifyFloorChanged(_rect);
    }
}

/// <summary>Paints a zone over a rectangle of tiles (None clears it).</summary>
public sealed class PaintZoneCommand : IBuildCommand
{
    private readonly TileRect _requested;
    private readonly ZoneType _zone;
    private TileRect _rect;
    private ZoneType[]? _previous;

    public PaintZoneCommand(TileRect rect, ZoneType zone)
    {
        _requested = rect;
        _zone = zone;
    }

    public string Description => _zone == ZoneType.None ? "Clear zone" : "Mark zone";

    public PlacementResult Execute(BuildingModel model)
    {
        _rect = _requested.Intersection(model.PlotTiles);
        if (_rect.IsEmpty) return PlacementError.OutsidePlot;
        var previous = new ZoneType[_rect.W * _rect.D];
        bool changed = false;
        for (int z = 0; z < _rect.D; z++)
        {
            for (int x = 0; x < _rect.W; x++)
            {
                ZoneType old = model.GetZone(new TilePos(_rect.X + x, _rect.Z + z));
                previous[z * _rect.W + x] = old;
                changed |= old != _zone;
            }
        }

        if (!changed) return PlacementError.NothingToDo;
        for (int z = 0; z < _rect.D; z++)
            for (int x = 0; x < _rect.W; x++)
                model.SetZoneRaw(new TilePos(_rect.X + x, _rect.Z + z), _zone);
        _previous = previous;
        model.NotifyZoneChanged(_rect);
        return PlacementResult.Success;
    }

    public void Undo(BuildingModel model)
    {
        if (_previous is null) return;
        for (int z = 0; z < _rect.D; z++)
            for (int x = 0; x < _rect.W; x++)
                model.SetZoneRaw(new TilePos(_rect.X + x, _rect.Z + z), _previous[z * _rect.W + x]);
        model.NotifyZoneChanged(_rect);
    }
}

/// <summary>Refinishes one face of existing wall segments. Edges without a wall are skipped.</summary>
public sealed class PaintWallFaceCommand : IBuildCommand
{
    private readonly EdgePos[] _edges;
    private readonly bool _positiveFace;
    private readonly int _materialIndex;
    private readonly List<(EdgePos Edge, WallSegment Old)> _changes = new();

    /// <param name="positiveFace">True for the face on the positive side of each edge (towards +Z or +X).</param>
    public PaintWallFaceCommand(IEnumerable<EdgePos> edges, bool positiveFace, int materialIndex)
    {
        _edges = new HashSet<EdgePos>(edges).ToArraySorted();
        _positiveFace = positiveFace;
        _materialIndex = materialIndex;
    }

    public string Description => "Paint wall";
    public int ChangedSegments => _changes.Count;

    public PlacementResult Execute(BuildingModel model)
    {
        if (_materialIndex < 0 || _materialIndex >= model.Registry.WallMaterials.Count) return PlacementError.UnknownItem;
        _changes.Clear();
        bool anyWall = false;
        foreach (EdgePos e in _edges)
        {
            if (!model.TryGetWall(e, out WallSegment old)) continue;
            anyWall = true;
            if (old.WithFace(_positiveFace, _materialIndex) != old) _changes.Add((e, old));
        }

        if (_changes.Count == 0) return anyWall ? PlacementError.NothingToDo : PlacementError.NeedsWall;
        foreach ((EdgePos e, WallSegment old) in _changes) model.SetWallRaw(e, old.WithFace(_positiveFace, _materialIndex));
        model.NotifyWallsChanged();
        return PlacementResult.Success;
    }

    public void Undo(BuildingModel model)
    {
        foreach ((EdgePos e, WallSegment old) in _changes) model.SetWallRaw(e, old);
        if (_changes.Count > 0) model.NotifyWallsChanged();
    }
}

/// <summary>Builds wall segments on a set of edges. Edges that cannot take a wall are skipped.</summary>
public sealed class BuildWallsCommand : IBuildCommand
{
    private readonly EdgePos[] _edges;
    private readonly int _materialIndex;
    private readonly List<(EdgePos Edge, bool Had, WallSegment Old)> _changes = new();

    public BuildWallsCommand(IEnumerable<EdgePos> edges, int materialIndex)
    {
        _edges = new HashSet<EdgePos>(edges).ToArraySorted();
        _materialIndex = materialIndex;
    }

    public string Description => "Build walls";
    public int ChangedSegments => _changes.Count;

    public PlacementResult Execute(BuildingModel model)
    {
        if (_materialIndex < 0 || _materialIndex >= model.Registry.WallMaterials.Count) return PlacementError.UnknownItem;
        _changes.Clear();
        PlacementResult firstFailure = PlacementError.NothingToDo;
        var wall = new WallSegment(_materialIndex);

        foreach (EdgePos e in _edges)
        {
            bool had = model.TryGetWall(e, out WallSegment old);
            if (had && old == wall) continue;
            if (!had)
            {
                PlacementResult r = PlacementValidator.CanPlaceWall(model, e);
                if (!r.Ok)
                {
                    if (firstFailure.Error == PlacementError.NothingToDo) firstFailure = r;
                    continue;
                }
            }

            _changes.Add((e, had, old));
        }

        if (_changes.Count == 0) return firstFailure;
        foreach ((EdgePos e, _, _) in _changes) model.SetWallRaw(e, wall);
        model.NotifyWallsChanged();
        return PlacementResult.Success;
    }

    public void Undo(BuildingModel model)
    {
        foreach ((EdgePos e, bool had, WallSegment old) in _changes)
        {
            if (had) model.SetWallRaw(e, old);
            else model.RemoveWallRaw(e);
        }

        if (_changes.Count > 0) model.NotifyWallsChanged();
    }
}

/// <summary>Removes wall segments. Doors and windows in a removed segment are removed with it.</summary>
public sealed class RemoveWallsCommand : IBuildCommand
{
    private readonly EdgePos[] _edges;
    private readonly List<(EdgePos Edge, WallSegment Old)> _removedWalls = new();
    private readonly List<PlacedOpening> _removedOpenings = new();

    public RemoveWallsCommand(IEnumerable<EdgePos> edges) => _edges = new HashSet<EdgePos>(edges).ToArraySorted();

    public string Description => "Remove walls";
    public int RemovedSegments => _removedWalls.Count;

    public PlacementResult Execute(BuildingModel model)
    {
        _removedWalls.Clear();
        _removedOpenings.Clear();

        foreach (EdgePos e in _edges)
        {
            if (!model.TryGetWall(e, out WallSegment old)) continue;
            PlacedOpening? opening = model.GetOpeningAt(e);
            if (opening is not null)
            {
                _removedOpenings.Add(opening);
                model.RemoveOpening(opening.Id);
            }

            _removedWalls.Add((e, old));
        }

        if (_removedWalls.Count == 0) return PlacementError.NothingToDo;
        foreach ((EdgePos e, _) in _removedWalls) model.RemoveWallRaw(e);
        model.NotifyWallsChanged();
        return PlacementResult.Success;
    }

    public void Undo(BuildingModel model)
    {
        foreach ((EdgePos e, WallSegment old) in _removedWalls) model.SetWallRaw(e, old);
        if (_removedWalls.Count > 0) model.NotifyWallsChanged();
        foreach (PlacedOpening o in _removedOpenings) model.AddOpening(o);
    }
}

/// <summary>Builds a door or window into existing wall segments.</summary>
public sealed class PlaceOpeningCommand : IBuildCommand
{
    private readonly int _defIndex;
    private readonly EdgePos _start;
    private readonly bool _flipped;
    private int _id;

    public PlaceOpeningCommand(int defIndex, EdgePos start, bool flipped)
    {
        _defIndex = defIndex;
        _start = start;
        _flipped = flipped;
    }

    public string Description { get; private set; } = "Place door or window";

    /// <summary>Id of the opening once the command has executed.</summary>
    public int OpeningId => _id;

    public PlacementResult Execute(BuildingModel model)
    {
        if (_defIndex < 0 || _defIndex >= model.Registry.Openings.Count) return PlacementError.UnknownItem;
        PlacementResult r = PlacementValidator.CanPlaceOpening(model, model.Registry.Openings[_defIndex], _start);
        if (!r.Ok) return r;
        if (_id == 0) _id = model.AllocateId();
        Description = model.Registry.Openings[_defIndex].Kind == OpeningKind.Window ? "Place window" : "Place door";
        model.AddOpening(new PlacedOpening { Id = _id, DefIndex = _defIndex, Start = _start, Flipped = _flipped });
        model.NotifyWallsChanged();
        return PlacementResult.Success;
    }

    public void Undo(BuildingModel model)
    {
        if (_id == 0 || !model.Openings.ContainsKey(_id)) return;
        model.RemoveOpening(_id);
        model.NotifyWallsChanged();
    }
}

/// <summary>Removes a door or window, leaving the wall intact.</summary>
public sealed class RemoveOpeningCommand : IBuildCommand
{
    private readonly int _id;
    private PlacedOpening? _removed;

    public RemoveOpeningCommand(int openingId) => _id = openingId;

    public string Description { get; private set; } = "Remove door or window";

    public PlacementResult Execute(BuildingModel model)
    {
        if (!model.Openings.TryGetValue(_id, out PlacedOpening? opening)) return PlacementError.UnknownItem;
        _removed = opening;
        Description = model.DefOf(opening).Kind == OpeningKind.Window ? "Remove window" : "Remove door";
        model.RemoveOpening(_id);
        model.NotifyWallsChanged();
        return PlacementResult.Success;
    }

    public void Undo(BuildingModel model)
    {
        if (_removed is null) return;
        model.AddOpening(_removed);
        model.NotifyWallsChanged();
    }
}

/// <summary>Places a piece of equipment.</summary>
public sealed class PlaceObjectCommand : IBuildCommand
{
    private readonly int _defIndex;
    private readonly CellPos _position;
    private readonly Rotation _rotation;
    private int _id;

    public PlaceObjectCommand(int defIndex, CellPos position, Rotation rotation)
    {
        _defIndex = defIndex;
        _position = position;
        _rotation = rotation;
    }

    public string Description => "Place object";

    /// <summary>Id of the object once the command has executed.</summary>
    public int ObjectId => _id;

    public PlacementResult Execute(BuildingModel model)
    {
        if (_defIndex < 0 || _defIndex >= model.Registry.Equipment.Count) return PlacementError.UnknownItem;
        EquipmentDef def = model.Registry.Equipment[_defIndex];
        PlacementResult r = PlacementValidator.CanPlaceObject(model, def, _position, _rotation);
        if (!r.Ok) return r;
        if (_id == 0) _id = model.AllocateId();
        model.AddObject(new PlacedObject { Id = _id, DefIndex = _defIndex, Position = _position, Rotation = _rotation });
        return PlacementResult.Success;
    }

    public void Undo(BuildingModel model)
    {
        if (_id != 0 && model.Objects.ContainsKey(_id)) model.RemoveObject(_id);
    }
}

/// <summary>Removes a piece of equipment.</summary>
public sealed class RemoveObjectCommand : IBuildCommand
{
    private readonly int _id;
    private PlacedObject? _removed;

    public RemoveObjectCommand(int objectId) => _id = objectId;

    public string Description => "Remove object";

    public PlacementResult Execute(BuildingModel model)
    {
        if (!model.Objects.TryGetValue(_id, out PlacedObject? obj)) return PlacementError.UnknownItem;
        _removed = obj;
        model.RemoveObject(_id);
        return PlacementResult.Success;
    }

    public void Undo(BuildingModel model)
    {
        if (_removed is not null) model.AddObject(_removed);
    }
}

/// <summary>Moves and/or rotates a piece of equipment.</summary>
public sealed class MoveObjectCommand : IBuildCommand
{
    private readonly int _id;
    private readonly CellPos _position;
    private readonly Rotation _rotation;
    private CellPos _oldPosition;
    private Rotation _oldRotation;
    private bool _applied;

    public MoveObjectCommand(int objectId, CellPos position, Rotation rotation)
    {
        _id = objectId;
        _position = position;
        _rotation = rotation;
    }

    public string Description => "Move object";

    public PlacementResult Execute(BuildingModel model)
    {
        if (!model.Objects.TryGetValue(_id, out PlacedObject? obj)) return PlacementError.UnknownItem;
        if (obj.Position == _position && obj.Rotation == _rotation) return PlacementError.NothingToDo;
        PlacementResult r = PlacementValidator.CanPlaceObject(model, model.DefOf(obj), _position, _rotation, _id);
        if (!r.Ok) return r;
        _oldPosition = obj.Position;
        _oldRotation = obj.Rotation;
        model.MoveObject(_id, _position, _rotation);
        _applied = true;
        return PlacementResult.Success;
    }

    public void Undo(BuildingModel model)
    {
        if (!_applied || !model.Objects.ContainsKey(_id)) return;
        model.MoveObject(_id, _oldPosition, _oldRotation);
        _applied = false;
    }
}

/// <summary>
/// Moves and/or rotates several pieces of equipment together. The objects in the group do not get in
/// each other's way: the whole group is lifted, then put down in its new arrangement. If any object
/// does not fit, nothing moves.
/// </summary>
public sealed class TransformObjectsCommand : IBuildCommand
{
    private readonly (int Id, CellPos Position, Rotation Rotation)[] _targets;
    private (int Id, CellPos Position, Rotation Rotation)[]? _before;

    public TransformObjectsCommand(IEnumerable<(int Id, CellPos Position, Rotation Rotation)> targets) =>
        _targets = new List<(int, CellPos, Rotation)>(targets).ToArray();

    public string Description => _targets.Length == 1 ? "Move object" : $"Move {_targets.Length} objects";

    public PlacementResult Execute(BuildingModel model) => Apply(model, commit: true);

    /// <summary>
    /// Checks whether the move would succeed, without changing anything. Used for the live preview
    /// while a group is being dragged.
    /// </summary>
    public PlacementResult Validate(BuildingModel model) => Apply(model, commit: false);

    private PlacementResult Apply(BuildingModel model, bool commit)
    {
        if (_targets.Length == 0) return PlacementError.NothingToDo;

        var originals = new PlacedObject[_targets.Length];
        bool changed = false;
        for (int i = 0; i < _targets.Length; i++)
        {
            if (!model.Objects.TryGetValue(_targets[i].Id, out PlacedObject? obj)) return PlacementError.UnknownItem;
            for (int j = 0; j < i; j++)
                if (_targets[j].Id == obj.Id) return PlacementError.UnknownItem;
            originals[i] = obj;
            changed |= obj.Position != _targets[i].Position || obj.Rotation != _targets[i].Rotation;
        }

        if (!changed) return PlacementError.NothingToDo;

        // Lift the whole group, then check each object against what is left and against the ones
        // already put down.
        foreach (PlacedObject obj in originals) model.RemoveObjectSilently(obj.Id);
        PlacementResult failure = PlacementResult.Success;
        int placed = 0;
        for (; placed < _targets.Length; placed++)
        {
            (_, CellPos position, Rotation rotation) = _targets[placed];
            failure = PlacementValidator.CanPlaceObject(model, model.DefOf(originals[placed]), position, rotation);
            if (!failure.Ok) break;
            model.AddObjectSilently(originals[placed] with { Position = position, Rotation = rotation });
        }

        if (!failure.Ok || !commit)
        {
            for (int i = 0; i < placed; i++) model.RemoveObjectSilently(originals[i].Id);
            foreach (PlacedObject obj in originals) model.AddObjectSilently(obj);
            return failure;
        }

        _before = new (int, CellPos, Rotation)[originals.Length];
        for (int i = 0; i < originals.Length; i++)
        {
            _before[i] = (originals[i].Id, originals[i].Position, originals[i].Rotation);
            model.NotifyObjectMoved(originals[i], model.Objects[originals[i].Id]);
        }

        return PlacementResult.Success;
    }

    public void Undo(BuildingModel model)
    {
        if (_before is null) return;
        var current = new PlacedObject[_before.Length];
        for (int i = 0; i < _before.Length; i++)
        {
            current[i] = model.Objects[_before[i].Id];
            model.RemoveObjectSilently(_before[i].Id);
        }

        for (int i = 0; i < _before.Length; i++)
        {
            PlacedObject restored = current[i] with { Position = _before[i].Position, Rotation = _before[i].Rotation };
            model.AddObjectSilently(restored);
            model.NotifyObjectMoved(current[i], restored);
        }

        _before = null;
    }
}

/// <summary>Several commands treated as one step. If any fails, the ones already applied are rolled back.</summary>
public sealed class CompositeCommand : IBuildCommand
{
    private readonly IReadOnlyList<IBuildCommand> _commands;

    public CompositeCommand(string description, IReadOnlyList<IBuildCommand> commands)
    {
        Description = description;
        _commands = commands;
    }

    public string Description { get; }

    public PlacementResult Execute(BuildingModel model)
    {
        if (_commands.Count == 0) return PlacementError.NothingToDo;
        for (int i = 0; i < _commands.Count; i++)
        {
            PlacementResult r = _commands[i].Execute(model);
            if (r.Ok) continue;
            for (int j = i - 1; j >= 0; j--) _commands[j].Undo(model);
            return r;
        }

        return PlacementResult.Success;
    }

    public void Undo(BuildingModel model)
    {
        for (int i = _commands.Count - 1; i >= 0; i--) _commands[i].Undo(model);
    }
}

internal static class EdgeSetExtensions
{
    /// <summary>Copies the set to an array in a stable order so command results are deterministic.</summary>
    public static EdgePos[] ToArraySorted(this HashSet<EdgePos> set)
    {
        var array = new EdgePos[set.Count];
        set.CopyTo(array);
        Array.Sort(array, static (a, b) =>
        {
            int c = a.Axis.CompareTo(b.Axis);
            if (c != 0) return c;
            c = a.Z.CompareTo(b.Z);
            return c != 0 ? c : a.X.CompareTo(b.X);
        });
        return array;
    }
}
