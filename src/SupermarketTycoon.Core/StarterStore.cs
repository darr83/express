using System;
using System.Collections.Generic;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Staff;

namespace SupermarketTycoon.Core;

/// <summary>
/// A finished convenience store to take over instead of starting from a bare field: built, shelved,
/// stocked and staffed, with a small car park. Everything goes through the same commands and rules a
/// player uses, so it can be altered or pulled down like any other store.
/// </summary>
public static class StarterStore
{
    public const int MinWidth = 48;
    public const int MinDepth = 32;

    /// <summary>Which departments each kind of fixture is filled with, in turn.</summary>
    private static readonly Dictionary<string, string[]> Plan = new()
    {
        ["gondola_single_1000"] = new[] { "ambient_grocery", "tinned_food", "ambient_grocery", "biscuits_bakery" },
        ["gondola_double_1000"] = new[] { "crisps_snacks", "confectionery", "soft_drinks", "biscuits_bakery", "household", "alcohol", "personal_care", "household", "alcohol", "pet", "baby", "ambient_grocery" },
        ["gondola_end_1000"] = new[] { "soft_drinks", "confectionery", "crisps_snacks" },
        ["chiller_multideck_1000"] = new[] { "dairy_eggs", "dairy_eggs", "chilled_meals", "fresh_meat", "food_to_go" },
        ["chiller_drinks_glassdoor_1000"] = new[] { "soft_drinks" },
        ["freezer_upright_glassdoor_1000"] = new[] { "frozen" },
        ["produce_display_2000"] = new[] { "fruit_veg" },
        ["bakery_display_1000"] = new[] { "biscuits_bakery" },
        ["promo_stand_1000"] = new[] { "confectionery" },
    };

    private static readonly (string Id, int X, int Z, Rotation R)[] Items = BuildItems();

    private static (string, int, int, Rotation)[] BuildItems()
    {
        var items = new List<(string, int, int, Rotation)>();
        for (int i = 0; i < 12; i++) items.Add(("gondola_single_1000", 48 + i * 4, 32, Rotation.R0));
        items.Add(("produce_display_2000", 96, 32, Rotation.R0));
        items.Add(("bakery_display_1000", 104, 32, Rotation.R0));
        for (int i = 0; i < 5; i++) items.Add(("chiller_multideck_1000", 40, 40 + i * 4, Rotation.R90));
        for (int i = 0; i < 2; i++) items.Add(("chiller_drinks_glassdoor_1000", 40, 60 + i * 4, Rotation.R90));
        for (int i = 0; i < 3; i++) items.Add(("freezer_upright_glassdoor_1000", 108, 52 + i * 4, Rotation.R270));
        foreach (int x in new[] { 56, 72, 88 })
        {
            for (int i = 0; i < 4; i++) items.Add(("gondola_double_1000", x, 44 + i * 4, Rotation.R90));
            items.Add(("gondola_end_1000", x, 60, Rotation.R0));
        }

        items.AddRange(new[]
        {
            // The front of the shop.
            ("checkout_belt_3000", 72, 67, Rotation.R90), ("checkout_kiosk_2000", 86, 68, Rotation.R270),
            ("self_checkout_1000", 98, 74, Rotation.R180), ("self_checkout_1000", 104, 74, Rotation.R180),
            ("basket_stack_500", 46, 76, Rotation.R0),
            // The stock room.
            ("cold_store_2000", 114, 32, Rotation.R0), ("freezer_store_2000", 122, 32, Rotation.R0),
            ("pallet_racking_2000", 128, 40, Rotation.R270), ("pallet_racking_2000", 128, 48, Rotation.R270), ("pallet_racking_2000", 128, 56, Rotation.R270),
            ("staff_table_2000", 112, 60, Rotation.R90), ("staff_lockers_1000", 112, 70, Rotation.R90),
            // Outside.
            ("trolley_bay_2000", 72, 81, Rotation.R0), ("bench_2000", 88, 81, Rotation.R0), ("litter_bin_500", 98, 81, Rotation.R0),
            ("plant_pot_500", 48, 81, Rotation.R0), ("plant_pot_500", 63, 81, Rotation.R0), ("cycle_rack_2000", 38, 90, Rotation.R0),
            ("bollard_500", 44, 94, Rotation.R0), ("bollard_500", 52, 94, Rotation.R0), ("bollard_500", 60, 94, Rotation.R0),
            ("bollard_500", 68, 94, Rotation.R0), ("bollard_500", 76, 94, Rotation.R0), ("goods_in_point_500", 130, 84, Rotation.R0),
        });
        return items.ToArray();
    }

    /// <summary>
    /// Builds the store on a new simulation's empty plot. It costs nothing: the player's money is untouched.
    /// Returns what could not be placed, which is empty when the content is as expected.
    /// </summary>
    public static List<string> Build(Simulation sim)
    {
        var problems = new List<string>();
        BuildingModel b = sim.Building;
        DefinitionRegistry reg = sim.Registry;
        if (b.WidthTiles < MinWidth || b.DepthTiles < MinDepth)
        {
            problems.Add($"the plot must be at least {MinWidth} × {MinDepth} m");
            return problems;
        }

        long balance = sim.Finance.Balance;
        bool unlimited = sim.Finance.UnlimitedMoney, free = sim.Construction.FreeConstruction, instant = sim.Market.InstantDeliveries;
        sim.Finance.UnlimitedMoney = true;
        sim.Construction.FreeConstruction = true;
        sim.Market.InstantDeliveries = true;

        // The store stands in the middle of a larger plot.
        int ox = (b.WidthTiles - MinWidth) / 2, oz = (b.DepthTiles - MinDepth) / 2;
        void Run(IBuildCommand command, string what)
        {
            PlacementResult result = sim.Construction.Execute(command);
            if (!result.Ok) problems.Add($"{what}: {result.Error}");
        }

        void Floor(int x, int z, int w, int d, string material) =>
            Run(new PaintFloorCommand(new TileRect(x + ox, z + oz, w, d), reg.FloorMaterials.IndexOf(material)), material);
        void Zone(int x, int z, int w, int d, ZoneType zone) => Run(new PaintZoneCommand(new TileRect(x + ox, z + oz, w, d), zone), zone.ToString());
        void Opening(string id, int x, int z, EdgeAxis axis, bool flipped = false) =>
            Run(new PlaceOpeningCommand(reg.Openings.IndexOf(id), new EdgePos(x + ox, z + oz, axis), flipped), id);

        Floor(10, 8, 18, 12, "tile_white");
        Floor(28, 8, 5, 12, "concrete");
        Floor(8, 20, 27, 4, "paving");
        Floor(8, 24, 27, 7, "tarmac");
        int brick = reg.WallMaterials.IndexOf("brick_red"), white = reg.WallMaterials.IndexOf("plaster_white");
        Run(new BuildWallsCommand(ConstructionSystem.EdgesAroundRect(10 + ox, 8 + oz, 33 + ox, 20 + oz), brick), "outer walls");
        var partition = new List<EdgePos>();
        var west = new List<EdgePos>();
        var east = new List<EdgePos>();
        var north = new List<EdgePos>();
        var south = new List<EdgePos>();
        for (int z = 8; z < 20; z++)
        {
            partition.Add(new EdgePos(28 + ox, z + oz, EdgeAxis.Z));
            west.Add(new EdgePos(10 + ox, z + oz, EdgeAxis.Z));
            east.Add(new EdgePos(33 + ox, z + oz, EdgeAxis.Z));
        }

        for (int x = 10; x < 33; x++)
        {
            north.Add(new EdgePos(x + ox, 8 + oz, EdgeAxis.X));
            south.Add(new EdgePos(x + ox, 20 + oz, EdgeAxis.X));
        }

        Run(new BuildWallsCommand(partition, white), "partition");
        // White inside, brick outside.
        Run(new PaintWallFaceCommand(west, true, white), "west wall");
        Run(new PaintWallFaceCommand(north, true, white), "north wall");
        Run(new PaintWallFaceCommand(east, false, white), "east wall");
        Run(new PaintWallFaceCommand(south, false, white), "south wall");
        Opening("door_auto_entrance", 13, 20, EdgeAxis.X);
        Opening("window_2000", 17, 20, EdgeAxis.X);
        Opening("window_2000", 20, 20, EdgeAxis.X);
        Opening("window_2000", 23, 20, EdgeAxis.X);
        Opening("door_single", 28, 11, EdgeAxis.Z);
        Opening("door_double", 30, 20, EdgeAxis.X);

        Zone(10, 8, 18, 12, ZoneType.SalesFloor);
        Zone(28, 8, 5, 12, ZoneType.Warehouse);
        Zone(8, 25, 27, 6, ZoneType.CarPark);

        var placed = new List<(int Id, EquipmentDef Def)>();
        foreach ((string id, int x, int z, Rotation r) in Items)
        {
            int index = reg.Equipment.IndexOf(id);
            if (index < 0)
            {
                problems.Add($"{id}: not in the game's content");
                continue;
            }

            var command = new PlaceObjectCommand(index, new CellPos(x + ox * GridConstants.CellsPerTile, z + oz * GridConstants.CellsPerTile), r);
            Run(command, $"{id} at {x},{z}");
            if (command.ObjectId != 0) placed.Add((command.ObjectId, reg.Equipment[index]));
        }

        PlanShelves(sim, placed);
        // The stock room is small, so it takes several rounds of ordering and stacking to fill the shelves.
        for (int round = 0; round < 60; round++)
        {
            (int cases, long _, Stock.StockError _) = sim.Stock.OrderToFill();
            if (sim.Stock.RestockAll() == 0 && cases == 0) break;
        }

        // A little of the best sellers behind the scenes, so the first day's gaps can be filled.
        var sellers = new List<int>();
        for (int i = 0; i < reg.Products.Count; i++)
            if (sim.Stock.IsRanged(i)) sellers.Add(i);
        sellers.Sort((p, q) => reg.Products[q].BaseDemand.CompareTo(reg.Products[p].BaseDemand));
        foreach (int product in sellers)
        {
            TemperatureClass storage = reg.Products[product].Storage;
            if (reg.Products[product].ShelfLifeDays >= 5 && sim.Stock.StorageUsedCases(storage) * 5 < sim.Stock.StorageCapacityCases(storage) * 3) sim.Stock.OrderCases(product, 1);
        }

        // Two waves of applicants, so that every shift is covered through the week's days off.
        for (int wave = 0; wave < 2; wave++)
        {
            Hire(sim, StaffRole.Cashier, "early", "late", "day");
            Hire(sim, StaffRole.ShelfStacker, "early", "late", "long");
            Hire(sim, StaffRole.Cleaner, wave == 0 ? "late" : "day");
            Hire(sim, StaffRole.WarehouseAssistant, wave == 0 ? "early" : "day");
            if (wave == 0) Hire(sim, StaffRole.Manager, "day");
            sim.Staff.InviteMoreApplicants();
        }

        sim.Market.InstantDeliveries = instant;
        sim.Construction.FreeConstruction = free;
        sim.Finance.UnlimitedMoney = unlimited;
        sim.Finance.Restore(balance, new[] { new DayLedger { Day = sim.Clock.Day } });
        sim.Construction.ClearHistory();
        return problems;
    }

    private static void PlanShelves(Simulation sim, List<(int Id, EquipmentDef Def)> placed)
    {
        var used = new Dictionary<string, int>();
        foreach ((int id, EquipmentDef def) in placed)
        {
            if (!def.IsStockable || !Plan.TryGetValue(def.Id, out string[]? departments)) continue;
            used.TryGetValue(def.Id, out int n);
            used[def.Id] = n + 1;
            if (sim.Registry.Products.TryGetDepartment(departments[n % departments.Length], out int department)) sim.Stock.AutoFill(id, department);
        }
    }

    /// <summary>Takes on the best applicant left for each of the given shifts.</summary>
    private static void Hire(Simulation sim, StaffRole role, params string[] shifts)
    {
        foreach (string shift in shifts)
        {
            Applicant? best = null;
            foreach (Applicant a in sim.Staff.Applicants)
                if (a.Role == role && (best is null || a.Skill + a.Reliability > best.Skill + best.Reliability)) best = a;
            if (best is null) return;
            sim.Staff.Hire(best.Id, shift);
        }
    }
}
