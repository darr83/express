using System;
using System.Collections.Generic;
using System.Text.Json;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Core.Construction;

/// <summary>
/// A reusable design for a rectangular piece of a store: floors, zones, walls, doors, windows and
/// equipment, with positions relative to the rectangle's minimum corner. Content is referenced by string
/// id, so a blueprint file survives content being added or reordered, and can be shared between saves.
/// </summary>
public sealed class Blueprint
{
    public string Name { get; set; } = "";

    /// <summary>Size in metres.</summary>
    public int Width { get; set; }

    public int Depth { get; set; }

    public List<FloorItem> Floors { get; set; } = new();
    public List<ZoneItem> Zones { get; set; } = new();
    public List<WallItem> Walls { get; set; } = new();
    public List<OpeningItem> Openings { get; set; } = new();
    public List<ObjectItem> Objects { get; set; } = new();

    public sealed record FloorItem(int X, int Z, string Material);
    public sealed record ZoneItem(int X, int Z, string Zone);
    public sealed record WallItem(int X, int Z, int Axis, string Negative, string Positive);
    public sealed record OpeningItem(string Def, int X, int Z, int Axis, bool Flipped);
    public sealed record ObjectItem(string Def, int X, int Z, int Rot);

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };

    public bool IsEmpty => Floors.Count == 0 && Walls.Count == 0 && Objects.Count == 0 && Zones.Count == 0;

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>Reads a blueprint. Returns null if the text is not a usable blueprint.</summary>
    public static Blueprint? FromJson(string json)
    {
        try
        {
            Blueprint? b = JsonSerializer.Deserialize<Blueprint>(json, JsonOptions);
            return b is null || b.Width <= 0 || b.Depth <= 0 || b.Width > 512 || b.Depth > 512 ? null : b;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Copies everything inside a rectangle of tiles. Objects and openings count only if wholly inside.</summary>
    public static Blueprint Capture(BuildingModel b, TileRect area, string name)
    {
        area = area.Intersection(b.PlotTiles);
        DefinitionRegistry reg = b.Registry;
        var bp = new Blueprint { Name = name, Width = area.W, Depth = area.D };
        for (int z = 0; z < area.D; z++)
        {
            for (int x = 0; x < area.W; x++)
            {
                var t = new TilePos(area.X + x, area.Z + z);
                int floor = b.GetFloor(t);
                if (floor >= 0) bp.Floors.Add(new FloorItem(x, z, reg.FloorMaterials[floor].Id));
                ZoneType zone = b.GetZone(t);
                if (zone != ZoneType.None) bp.Zones.Add(new ZoneItem(x, z, ZoneInfo.Id(zone)));
            }
        }

        foreach ((EdgePos e, WallSegment w) in b.Walls)
        {
            if (!EdgeInside(e, area)) continue;
            bp.Walls.Add(new WallItem(e.X - area.X, e.Z - area.Z, (int)e.Axis, reg.WallMaterials[w.NegativeFace].Id, reg.WallMaterials[w.PositiveFace].Id));
        }

        bp.Walls.Sort((p, q) => p.Axis != q.Axis ? p.Axis.CompareTo(q.Axis) : p.Z != q.Z ? p.Z.CompareTo(q.Z) : p.X.CompareTo(q.X));

        foreach (PlacedOpening o in b.Openings.Values)
        {
            bool inside = true;
            foreach (EdgePos e in b.EdgesOf(o)) inside &= EdgeInside(e, area);
            if (inside) bp.Openings.Add(new OpeningItem(b.DefOf(o).Id, o.Start.X - area.X, o.Start.Z - area.Z, (int)o.Start.Axis, o.Flipped));
        }

        CellRect cells = area.ToCells();
        foreach (PlacedObject o in b.Objects.Values)
        {
            if (!b.FootprintOf(o).IsInside(cells)) continue;
            bp.Objects.Add(new ObjectItem(b.DefOf(o).Id, o.Position.X - cells.X, o.Position.Z - cells.Z, (int)o.Rotation));
        }

        return bp;
    }

    private static bool EdgeInside(EdgePos e, TileRect r) => e.Axis == EdgeAxis.X
        ? e.X >= r.X && e.X < r.MaxX && e.Z >= r.Z && e.Z <= r.MaxZ
        : e.X >= r.X && e.X <= r.MaxX && e.Z >= r.Z && e.Z < r.MaxZ;

    /// <summary>The same design turned a quarter turn, the way the R key turns equipment.</summary>
    public Blueprint Rotated(DefinitionRegistry reg)
    {
        // A quarter turn maps the point (x, z) to (z, Width - x).
        const int n = GridConstants.CellsPerTile;
        var r = new Blueprint { Name = Name, Width = Depth, Depth = Width };
        foreach (FloorItem f in Floors) r.Floors.Add(f with { X = f.Z, Z = Width - 1 - f.X });
        foreach (ZoneItem z in Zones) r.Zones.Add(z with { X = z.Z, Z = Width - 1 - z.X });
        foreach (WallItem w in Walls)
        {
            r.Walls.Add(w.Axis == (int)EdgeAxis.X
                ? new WallItem(w.Z, Width - 1 - w.X, (int)EdgeAxis.Z, w.Negative, w.Positive)
                : new WallItem(w.Z, Width - w.X, (int)EdgeAxis.X, w.Positive, w.Negative));
        }

        foreach (OpeningItem o in Openings)
        {
            int span = reg.Openings.TryGetIndex(o.Def, out int index) ? reg.Openings[index].SpanTiles : 1;
            r.Openings.Add(o.Axis == (int)EdgeAxis.X
                ? new OpeningItem(o.Def, o.Z, Width - o.X - span, (int)EdgeAxis.Z, o.Flipped)
                : new OpeningItem(o.Def, o.Z, Width - o.X, (int)EdgeAxis.X, !o.Flipped));
        }

        foreach (ObjectItem o in Objects)
        {
            if (!reg.Equipment.TryGetIndex(o.Def, out int index))
            {
                continue;
            }

            (int w, _) = Footprints.Size(reg.Equipment[index], (Rotation)o.Rot);
            r.Objects.Add(new ObjectItem(o.Def, o.Z, Width * n - o.X - w, (o.Rot + 1) & 3));
        }

        return r;
    }

    /// <summary>
    /// One command that builds the whole design with its minimum corner on <paramref name="origin"/>.
    /// It either builds everything or nothing. Content that no longer exists is left out.
    /// </summary>
    public IBuildCommand ToCommand(DefinitionRegistry reg, TilePos origin)
    {
        const int n = GridConstants.CellsPerTile;
        var commands = new List<IBuildCommand>();

        // Floors and zones as horizontal runs of the same value.
        AddRuns(Floors, f => (f.X, f.Z, f.Material), (x, z, length, id) =>
        {
            if (reg.FloorMaterials.TryGetIndex(id, out int material))
                commands.Add(new Tolerant(new PaintFloorCommand(new TileRect(origin.X + x, origin.Z + z, length, 1), material)));
        });
        AddRuns(Zones, z => (z.X, z.Z, z.Zone), (x, z, length, id) =>
        {
            ZoneType zone = ZoneInfo.FromId(id);
            if (zone != ZoneType.None) commands.Add(new Tolerant(new PaintZoneCommand(new TileRect(origin.X + x, origin.Z + z, length, 1), zone)));
        });

        // Walls grouped by finish, then the faces that differ.
        var byMaterial = new Dictionary<int, List<EdgePos>>();
        var otherFaces = new Dictionary<int, List<EdgePos>>();
        foreach (WallItem w in Walls)
        {
            if (!reg.WallMaterials.TryGetIndex(w.Negative, out int negative)) continue;
            var edge = new EdgePos(origin.X + w.X, origin.Z + w.Z, (EdgeAxis)w.Axis);
            Bucket(byMaterial, negative).Add(edge);
            if (w.Positive != w.Negative && reg.WallMaterials.TryGetIndex(w.Positive, out int positive)) Bucket(otherFaces, positive).Add(edge);
        }

        foreach ((int material, List<EdgePos> edges) in byMaterial) commands.Add(new AllEdges(new BuildWallsCommand(edges, material), edges));
        foreach ((int material, List<EdgePos> edges) in otherFaces) commands.Add(new Tolerant(new PaintWallFaceCommand(edges, true, material)));

        foreach (ObjectItem o in Objects)
        {
            if (reg.Equipment.TryGetIndex(o.Def, out int def))
                commands.Add(new PlaceObjectCommand(def, new CellPos(origin.X * n + o.X, origin.Z * n + o.Z), (Rotation)(o.Rot & 3)));
        }

        foreach (OpeningItem o in Openings)
        {
            if (reg.Openings.TryGetIndex(o.Def, out int def))
                commands.Add(new PlaceOpeningCommand(def, new EdgePos(origin.X + o.X, origin.Z + o.Z, (EdgeAxis)o.Axis), o.Flipped));
        }

        return new CompositeCommand($"Place blueprint '{Name}'", commands);
    }

    private static List<EdgePos> Bucket(Dictionary<int, List<EdgePos>> map, int key)
    {
        if (!map.TryGetValue(key, out List<EdgePos>? list)) map[key] = list = new List<EdgePos>();
        return list;
    }

    private static void AddRuns<T>(List<T> items, Func<T, (int X, int Z, string Value)> read, Action<int, int, int, string> emit)
    {
        var sorted = new List<(int X, int Z, string Value)>(items.Count);
        foreach (T item in items) sorted.Add(read(item));
        sorted.Sort((p, q) => p.Z != q.Z ? p.Z.CompareTo(q.Z) : p.X.CompareTo(q.X));
        for (int i = 0; i < sorted.Count;)
        {
            int j = i + 1;
            while (j < sorted.Count && sorted[j].Z == sorted[i].Z && sorted[j].X == sorted[j - 1].X + 1 && sorted[j].Value == sorted[i].Value) j++;
            emit(sorted[i].X, sorted[i].Z, j - i, sorted[i].Value);
            i = j;
        }
    }

    /// <summary>Wraps a command so that "nothing to change" does not abort the blueprint (the floor is already there, say).</summary>
    private sealed class Tolerant : IBuildCommand
    {
        private readonly IBuildCommand _inner;
        private bool _applied;

        public Tolerant(IBuildCommand inner) => _inner = inner;

        public string Description => _inner.Description;

        public PlacementResult Execute(BuildingModel model)
        {
            PlacementResult r = _inner.Execute(model);
            _applied = r.Ok;
            return r.Ok || r.Error == PlacementError.NothingToDo ? PlacementResult.Success : r;
        }

        public void Undo(BuildingModel model)
        {
            if (_applied) _inner.Undo(model);
            _applied = false;
        }
    }

    /// <summary>Builds walls and then insists that every edge really has one, so a design is never left with gaps.</summary>
    private sealed class AllEdges : IBuildCommand
    {
        private readonly BuildWallsCommand _inner;
        private readonly List<EdgePos> _edges;
        private bool _applied;

        public AllEdges(BuildWallsCommand inner, List<EdgePos> edges)
        {
            _inner = inner;
            _edges = edges;
        }

        public string Description => _inner.Description;

        public PlacementResult Execute(BuildingModel model)
        {
            foreach (EdgePos e in _edges)
            {
                if (model.HasWall(e)) continue;
                PlacementResult check = PlacementValidator.CanPlaceWall(model, e);
                if (!check.Ok) return check;
            }

            PlacementResult r = _inner.Execute(model);
            _applied = r.Ok;
            return r.Ok || r.Error == PlacementError.NothingToDo ? PlacementResult.Success : r;
        }

        public void Undo(BuildingModel model)
        {
            if (_applied) _inner.Undo(model);
            _applied = false;
        }
    }
}
