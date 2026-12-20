using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Core.Persistence;

/// <summary>Summary information about a save, shown in the save and load lists.</summary>
public sealed class SaveMeta
{
    public string Name { get; set; } = "";
    public DateTime SavedAtUtc { get; set; }
    public string GameVersion { get; set; } = "";
    public int PlotWidth { get; set; }
    public int PlotDepth { get; set; }
    public int FloorTiles { get; set; }
    public int WallSegments { get; set; }
    public int Objects { get; set; }
}

public sealed class SaveFormatException : Exception
{
    public SaveFormatException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>The result of loading a save file.</summary>
public sealed record LoadResult(Simulation Simulation, SaveMeta Meta, IReadOnlyList<string> Warnings);

/// <summary>
/// Converts the simulation to and from a compact, versioned save file (gzip-compressed JSON).
/// Content is referenced by stable string ids so saves survive content being added or reordered.
/// </summary>
public static class SaveSystem
{
    /// <summary>Version of the save layout. Increase when the layout changes and add a migration.</summary>
    public const int CurrentFormatVersion = 1;

    private static readonly byte[] GzipMagic = { 0x1f, 0x8b };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    // ---- save file layout ----

    private sealed class SaveDto
    {
        public int FormatVersion { get; set; }
        public SaveMeta Meta { get; set; } = new();
        public BuildingDto Building { get; set; } = new();
    }

    private sealed class BuildingDto
    {
        public int Width { get; set; }
        public int Depth { get; set; }
        public int NextId { get; set; }
        public List<string> FloorPalette { get; set; } = new();

        /// <summary>Base64 of one byte per tile, row by row: 0 = no floor, otherwise palette index + 1.</summary>
        public string FloorTiles { get; set; } = "";

        public List<string> WallPalette { get; set; } = new();

        /// <summary>Flat groups of four integers: x, z, axis, palette index.</summary>
        public List<int> Walls { get; set; } = new();

        public List<OpeningDto> Openings { get; set; } = new();
        public List<ObjectDto> Objects { get; set; } = new();
    }

    private sealed class OpeningDto
    {
        public int Id { get; set; }
        public string Def { get; set; } = "";
        public int X { get; set; }
        public int Z { get; set; }
        public int Axis { get; set; }
        public bool Flipped { get; set; }
    }

    private sealed class ObjectDto
    {
        public int Id { get; set; }
        public string Def { get; set; } = "";
        public int X { get; set; }
        public int Z { get; set; }
        public int Rot { get; set; }
    }

    // ---- saving ----

    public static byte[] Save(Simulation sim, string name, DateTime savedAtUtc)
    {
        BuildingModel b = sim.Building;
        DefinitionRegistry reg = sim.Registry;

        var dto = new SaveDto { FormatVersion = CurrentFormatVersion };
        BuildingDto bd = dto.Building;
        bd.Width = b.WidthTiles;
        bd.Depth = b.DepthTiles;
        bd.NextId = b.NextId;

        // Floors: palette of material ids actually used + one byte per tile.
        var floorPaletteIndex = new Dictionary<int, int>();
        var tiles = new byte[b.WidthTiles * b.DepthTiles];
        int floorCount = 0;
        for (int z = 0; z < b.DepthTiles; z++)
        {
            for (int x = 0; x < b.WidthTiles; x++)
            {
                int material = b.GetFloor(new TilePos(x, z));
                if (material < 0) continue;
                if (!floorPaletteIndex.TryGetValue(material, out int p))
                {
                    p = bd.FloorPalette.Count;
                    if (p >= 255) throw new InvalidOperationException("Too many floor materials in one save.");
                    floorPaletteIndex[material] = p;
                    bd.FloorPalette.Add(reg.FloorMaterials[material].Id);
                }

                tiles[z * b.WidthTiles + x] = (byte)(p + 1);
                floorCount++;
            }
        }

        bd.FloorTiles = Convert.ToBase64String(tiles);

        var wallPaletteIndex = new Dictionary<int, int>();
        foreach ((EdgePos e, WallSegment w) in b.Walls)
        {
            if (!wallPaletteIndex.TryGetValue(w.MaterialIndex, out int p))
            {
                p = bd.WallPalette.Count;
                wallPaletteIndex[w.MaterialIndex] = p;
                bd.WallPalette.Add(reg.WallMaterials[w.MaterialIndex].Id);
            }

            bd.Walls.Add(e.X);
            bd.Walls.Add(e.Z);
            bd.Walls.Add((int)e.Axis);
            bd.Walls.Add(p);
        }

        foreach (PlacedOpening o in b.Openings.Values)
        {
            bd.Openings.Add(new OpeningDto
            {
                Id = o.Id, Def = reg.Openings[o.DefIndex].Id, X = o.Start.X, Z = o.Start.Z, Axis = (int)o.Start.Axis, Flipped = o.Flipped,
            });
        }

        foreach (PlacedObject o in b.Objects.Values)
        {
            bd.Objects.Add(new ObjectDto
            {
                Id = o.Id, Def = reg.Equipment[o.DefIndex].Id, X = o.Position.X, Z = o.Position.Z, Rot = (int)o.Rotation,
            });
        }

        dto.Meta = new SaveMeta
        {
            Name = name,
            SavedAtUtc = savedAtUtc,
            GameVersion = Simulation.GameVersion,
            PlotWidth = b.WidthTiles,
            PlotDepth = b.DepthTiles,
            FloorTiles = floorCount,
            WallSegments = b.Walls.Count,
            Objects = b.Objects.Count,
        };

        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
        {
            JsonSerializer.Serialize(gzip, dto, JsonOptions);
        }

        return buffer.ToArray();
    }

    // ---- loading ----

    /// <summary>Reads only the summary of a save, for listing save slots.</summary>
    public static SaveMeta ReadMeta(byte[] data) => Parse(data).Meta;

    /// <summary>Rebuilds a simulation from save data.</summary>
    /// <exception cref="SaveFormatException">The data is not a usable save file.</exception>
    public static LoadResult Load(byte[] data, DefinitionRegistry registry)
    {
        SaveDto dto = Parse(data);
        BuildingDto bd = dto.Building;
        var warnings = new List<string>();

        if (bd.Width <= 0 || bd.Depth <= 0 || bd.Width > 4096 || bd.Depth > 4096)
            throw new SaveFormatException("The save has an invalid plot size.");

        var model = new BuildingModel(registry, bd.Width, bd.Depth);

        // Floors
        byte[] tiles;
        try
        {
            tiles = Convert.FromBase64String(bd.FloorTiles);
        }
        catch (FormatException e)
        {
            throw new SaveFormatException("The save has unreadable floor data.", e);
        }

        if (tiles.Length != bd.Width * bd.Depth) throw new SaveFormatException("The save has floor data of the wrong size.");
        int[] floorMap = MapPalette(bd.FloorPalette, registry.FloorMaterials, "floor material", warnings);
        for (int z = 0; z < bd.Depth; z++)
        {
            for (int x = 0; x < bd.Width; x++)
            {
                int p = tiles[z * bd.Width + x] - 1;
                if (p < 0) continue;
                if (p >= floorMap.Length) throw new SaveFormatException("The save has floor data that refers to a missing material.");
                if (floorMap[p] >= 0) model.SetFloorRaw(new TilePos(x, z), floorMap[p]);
            }
        }

        // Walls
        if (bd.Walls.Count % 4 != 0) throw new SaveFormatException("The save has incomplete wall data.");
        int[] wallMap = MapPalette(bd.WallPalette, registry.WallMaterials, "wall material", warnings);
        for (int i = 0; i < bd.Walls.Count; i += 4)
        {
            int axis = bd.Walls[i + 2], p = bd.Walls[i + 3];
            if (axis is < 0 or > 1 || p < 0 || p >= wallMap.Length) throw new SaveFormatException("The save has invalid wall data.");
            var edge = new EdgePos(bd.Walls[i], bd.Walls[i + 1], (EdgeAxis)axis);
            if (!model.InPlot(edge))
            {
                warnings.Add($"A wall at {edge} was outside the plot and was removed.");
                continue;
            }

            // A wall whose material no longer exists keeps standing, using the first available material.
            int material = wallMap[p] >= 0 ? wallMap[p] : 0;
            if (registry.WallMaterials.Count == 0) continue;
            model.SetWallRaw(edge, new WallSegment(material));
        }

        // Objects (before openings so door zones can be checked against them)
        foreach (ObjectDto o in bd.Objects)
        {
            if (!registry.Equipment.TryGetIndex(o.Def, out int defIndex))
            {
                warnings.Add($"Equipment '{o.Def}' no longer exists and was removed.");
                continue;
            }

            if (o.Id <= 0 || o.Rot is < 0 or > 3 || model.Objects.ContainsKey(o.Id) || model.Openings.ContainsKey(o.Id))
            {
                warnings.Add($"Equipment '{o.Def}' had invalid data and was removed.");
                continue;
            }

            EquipmentDef def = registry.Equipment[defIndex];
            var position = new CellPos(o.X, o.Z);
            var rotation = (Rotation)o.Rot;
            CellRect footprint = Footprints.Footprint(def, position, rotation);
            if (!footprint.IsInside(model.PlotCells) || Overlaps(model, footprint))
            {
                warnings.Add($"Equipment '{o.Def}' at {position} no longer fits and was removed.");
                continue;
            }

            model.AddObject(new PlacedObject { Id = o.Id, DefIndex = defIndex, Position = position, Rotation = rotation });
        }

        foreach (OpeningDto o in bd.Openings)
        {
            if (!registry.Openings.TryGetIndex(o.Def, out int defIndex))
            {
                warnings.Add($"Door or window '{o.Def}' no longer exists and was removed.");
                continue;
            }

            if (o.Id <= 0 || o.Axis is < 0 or > 1 || model.Objects.ContainsKey(o.Id) || model.Openings.ContainsKey(o.Id))
            {
                warnings.Add($"Door or window '{o.Def}' had invalid data and was removed.");
                continue;
            }

            OpeningDef def = registry.Openings[defIndex];
            var start = new EdgePos(o.X, o.Z, (EdgeAxis)o.Axis);
            bool fits = true;
            for (int i = 0; i < def.SpanTiles && fits; i++)
            {
                EdgePos e = start.Along(i);
                fits = model.HasWall(e) && model.GetOpeningAt(e) is null;
            }

            if (!fits)
            {
                warnings.Add($"Door or window '{o.Def}' at {start} no longer fits and was removed.");
                continue;
            }

            model.AddOpening(new PlacedOpening { Id = o.Id, DefIndex = defIndex, Start = start, Flipped = o.Flipped });
        }

        model.NextId = Math.Max(model.NextId, bd.NextId);
        return new LoadResult(new Simulation(registry, model), dto.Meta, warnings);
    }

    private static bool Overlaps(BuildingModel model, CellRect footprint)
    {
        for (int z = footprint.Z; z < footprint.MaxZ; z++)
            for (int x = footprint.X; x < footprint.MaxX; x++)
                if (model.GetObjectIdAt(new CellPos(x, z)) != 0) return true;
        return false;
    }

    private static int[] MapPalette<T>(List<string> palette, DefTable<T> table, string what, List<string> warnings) where T : class
    {
        var map = new int[palette.Count];
        for (int i = 0; i < palette.Count; i++)
        {
            if (table.TryGetIndex(palette[i], out int index))
            {
                map[i] = index;
            }
            else
            {
                map[i] = -1;
                warnings.Add($"The {what} '{palette[i]}' no longer exists.");
            }
        }

        return map;
    }

    private static SaveDto Parse(byte[] data)
    {
        if (data.Length < 2 || data[0] != GzipMagic[0] || data[1] != GzipMagic[1])
            throw new SaveFormatException("This is not a Supermarket Tycoon save file.");

        SaveDto? dto;
        try
        {
            using var input = new MemoryStream(data);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            dto = JsonSerializer.Deserialize<SaveDto>(gzip, JsonOptions);
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or EndOfStreamException)
        {
            throw new SaveFormatException("The save file is damaged and could not be read.", e);
        }

        if (dto is null) throw new SaveFormatException("The save file is empty.");
        if (dto.FormatVersion < 1) throw new SaveFormatException("The save file has no version.");
        if (dto.FormatVersion > CurrentFormatVersion)
            throw new SaveFormatException("This save was made by a newer version of the game.");

        // Migrations from older layouts will be applied here, one version step at a time.
        return dto;
    }
}
