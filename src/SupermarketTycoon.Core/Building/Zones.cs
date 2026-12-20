using System;
using System.Collections.Generic;
using SupermarketTycoon.Core.Common;

namespace SupermarketTycoon.Core.Building;

/// <summary>What an area of the plot is used for. Painted by the player, one value per 1 m tile.</summary>
public enum ZoneType : byte
{
    None = 0,
    SalesFloor = 1,
    Warehouse = 2,
    StaffOnly = 3,
    Office = 4,
    Toilets = 5,
    Bakery = 6,
    FreshCounters = 7,
    CarPark = 8,
    LoadingYard = 9,
}

public static class ZoneInfo
{
    public static readonly IReadOnlyList<ZoneType> All = new[]
    {
        ZoneType.SalesFloor, ZoneType.Warehouse, ZoneType.StaffOnly, ZoneType.Office, ZoneType.Toilets,
        ZoneType.Bakery, ZoneType.FreshCounters, ZoneType.CarPark, ZoneType.LoadingYard,
    };

    public static string Name(ZoneType zone) => zone switch
    {
        ZoneType.SalesFloor => "Sales floor",
        ZoneType.Warehouse => "Warehouse",
        ZoneType.StaffOnly => "Staff area",
        ZoneType.Office => "Office",
        ZoneType.Toilets => "Toilets",
        ZoneType.Bakery => "Bakery",
        ZoneType.FreshCounters => "Fresh counters",
        ZoneType.CarPark => "Car park",
        ZoneType.LoadingYard => "Loading yard",
        _ => "No zone",
    };

    /// <summary>Stable id used in save files and blueprints.</summary>
    public static string Id(ZoneType zone) => zone switch
    {
        ZoneType.SalesFloor => "sales_floor",
        ZoneType.Warehouse => "warehouse",
        ZoneType.StaffOnly => "staff_only",
        ZoneType.Office => "office",
        ZoneType.Toilets => "toilets",
        ZoneType.Bakery => "bakery",
        ZoneType.FreshCounters => "fresh_counters",
        ZoneType.CarPark => "car_park",
        ZoneType.LoadingYard => "loading_yard",
        _ => "",
    };

    public static ZoneType FromId(string? id)
    {
        foreach (ZoneType zone in All)
            if (Id(zone) == id) return zone;
        return ZoneType.None;
    }

    /// <summary>True for zones that customers may walk through.</summary>
    public static bool IsPublic(ZoneType zone) => zone is ZoneType.None or ZoneType.SalesFloor or ZoneType.FreshCounters or ZoneType.CarPark or ZoneType.Toilets;
}

/// <summary>An enclosed (or at least connected) area of indoor floor, found by flood fill between walls.</summary>
public sealed class Room
{
    public required int Id { get; init; }
    public required IReadOnlyList<TilePos> Tiles { get; init; }

    /// <summary>The zone covering most of the room, or None.</summary>
    public required ZoneType Zone { get; init; }

    /// <summary>A tile of the room close to its middle, for placing a label.</summary>
    public required TilePos LabelTile { get; init; }

    public int AreaM2 => Tiles.Count;
    public string Name => Zone == ZoneType.None ? "Room" : ZoneInfo.Name(Zone);
}

/// <summary>Finds the rooms of a building. Doors and windows count as wall: each room is one side of them.</summary>
public static class RoomFinder
{
    public static List<Room> Find(BuildingModel b)
    {
        int w = b.WidthTiles, d = b.DepthTiles;
        var seen = new bool[w * d];
        var rooms = new List<Room>();
        var queue = new Queue<TilePos>();
        var counts = new int[256];

        for (int z = 0; z < d; z++)
        {
            for (int x = 0; x < w; x++)
            {
                if (seen[z * w + x] || !b.HasIndoorFloor(new TilePos(x, z))) continue;
                var tiles = new List<TilePos>();
                Array.Clear(counts);
                long sumX = 0, sumZ = 0;
                seen[z * w + x] = true;
                queue.Enqueue(new TilePos(x, z));
                while (queue.Count > 0)
                {
                    TilePos t = queue.Dequeue();
                    tiles.Add(t);
                    counts[(int)b.GetZone(t)]++;
                    sumX += t.X;
                    sumZ += t.Z;
                    Visit(b, seen, queue, t, new TilePos(t.X + 1, t.Z), new EdgePos(t.X + 1, t.Z, EdgeAxis.Z));
                    Visit(b, seen, queue, t, new TilePos(t.X - 1, t.Z), new EdgePos(t.X, t.Z, EdgeAxis.Z));
                    Visit(b, seen, queue, t, new TilePos(t.X, t.Z + 1), new EdgePos(t.X, t.Z + 1, EdgeAxis.X));
                    Visit(b, seen, queue, t, new TilePos(t.X, t.Z - 1), new EdgePos(t.X, t.Z, EdgeAxis.X));
                }

                ZoneType zone = ZoneType.None;
                int best = 0;
                foreach (ZoneType candidate in ZoneInfo.All)
                {
                    if (counts[(int)candidate] <= best) continue;
                    best = counts[(int)candidate];
                    zone = candidate;
                }

                // The label goes on the room tile nearest the centre of mass (which may itself be outside an L-shaped room).
                double cx = (double)sumX / tiles.Count, cz = (double)sumZ / tiles.Count;
                TilePos label = tiles[0];
                double bestDistance = double.MaxValue;
                foreach (TilePos t in tiles)
                {
                    double distance = (t.X - cx) * (t.X - cx) + (t.Z - cz) * (t.Z - cz);
                    if (distance >= bestDistance) continue;
                    bestDistance = distance;
                    label = t;
                }

                rooms.Add(new Room { Id = rooms.Count + 1, Tiles = tiles, Zone = zone, LabelTile = label });
            }
        }

        return rooms;
    }

    private static void Visit(BuildingModel b, bool[] seen, Queue<TilePos> queue, TilePos from, TilePos to, EdgePos between)
    {
        if (!b.InPlot(to) || b.HasWall(between)) return;
        int index = to.Z * b.WidthTiles + to.X;
        if (seen[index] || !b.HasIndoorFloor(to)) return;
        seen[index] = true;
        queue.Enqueue(to);
    }
}
