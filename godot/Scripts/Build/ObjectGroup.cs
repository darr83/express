using System.Collections.Generic;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Build;

/// <summary>
/// An arrangement of equipment that is not part of the building: what is on the clipboard, or what the
/// paste tool is about to put down. Positions are offsets from the minimum corner of the arrangement.
/// </summary>
public sealed class ObjectGroup
{
    public readonly record struct Item(int DefIndex, CellPos Offset, Rotation Rotation);

    private ObjectGroup(IReadOnlyList<Item> items, int widthCells, int depthCells)
    {
        Items = items;
        WidthCells = widthCells;
        DepthCells = depthCells;
    }

    public IReadOnlyList<Item> Items { get; }
    public int WidthCells { get; }
    public int DepthCells { get; }

    /// <summary>Copies the given placed objects. Returns null if none of them exist.</summary>
    public static ObjectGroup? FromObjects(BuildingModel building, IEnumerable<int> ids)
    {
        var raw = new List<Item>();
        foreach (int id in ids)
            if (building.Objects.TryGetValue(id, out PlacedObject? o)) raw.Add(new Item(o.DefIndex, o.Position, o.Rotation));
        return raw.Count == 0 ? null : Normalised(building.Registry, raw);
    }

    /// <summary>The same arrangement turned a quarter turn, the way the R key turns a single object.</summary>
    public ObjectGroup Rotated(DefinitionRegistry registry)
    {
        var turned = new List<Item>(Items.Count);
        foreach (Item item in Items)
        {
            (CellPos position, Rotation rotation) = Footprints.RotateAbout(registry.Equipment[item.DefIndex], item.Offset, item.Rotation, new CellPos(0, 0));
            turned.Add(new Item(item.DefIndex, position, rotation));
        }

        return Normalised(registry, turned);
    }

    private static ObjectGroup Normalised(DefinitionRegistry registry, List<Item> items)
    {
        int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
        foreach (Item item in items)
        {
            (int w, int d) = Footprints.Size(registry.Equipment[item.DefIndex], item.Rotation);
            minX = System.Math.Min(minX, item.Offset.X);
            minZ = System.Math.Min(minZ, item.Offset.Z);
            maxX = System.Math.Max(maxX, item.Offset.X + w);
            maxZ = System.Math.Max(maxZ, item.Offset.Z + d);
        }

        var result = new List<Item>(items.Count);
        foreach (Item item in items) result.Add(item with { Offset = new CellPos(item.Offset.X - minX, item.Offset.Z - minZ) });
        return new ObjectGroup(result, maxX - minX, maxZ - minZ);
    }
}
