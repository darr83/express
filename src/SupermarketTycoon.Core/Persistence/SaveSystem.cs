using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Core.Economy;
using SupermarketTycoon.Core.Products;
using SupermarketTycoon.Core.Stock;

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
    public const int CurrentFormatVersion = 6;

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

        /// <summary>Clock, money, prices and stock. Absent before version 3.</summary>
        public GameDto? Game { get; set; }
    }

    private sealed class GameDto
    {
        public int Day { get; set; }
        public double Minute { get; set; }
        public long Balance { get; set; }
        public long StartingMoney { get; set; }
        public bool UnlimitedMoney { get; set; }
        public long WastedUnits { get; set; }
        public double Reputation { get; set; } = 50;
        public long Served { get; set; }
        public int[]? Hours { get; set; }
        public double Cleanliness { get; set; } = 100;
        public List<EmployeeDto> Staff { get; set; } = new();
        public bool FreeConstruction { get; set; }
        public Dictionary<string, int> Promotions { get; set; } = new();

        /// <summary>Per product: seven days of unit sales, then the all-time total.</summary>
        public Dictionary<string, long[]> Sales { get; set; } = new();
        public bool Loyalty { get; set; }
        public int Members { get; set; }
        public List<CampaignDto> Campaigns { get; set; } = new();
        public List<string> ResearchDone { get; set; } = new();
        public string? ResearchNow { get; set; }
        public int ResearchDays { get; set; }
        public List<BrokenDto> Broken { get; set; } = new();
        public bool SundayRules { get; set; } = true;
        public bool Shoplifting { get; set; } = true;
        public bool Breakdowns { get; set; } = true;
        public bool HomeDelivery { get; set; }
        public int HomeDelivered { get; set; }
        public Economy.MarketSnapshot? Market { get; set; }
        public List<LoanDto> Loans { get; set; } = new();
        public int DaysOverLimit { get; set; }
        public bool Bankrupt { get; set; }

        /// <summary>Delivered stock waiting at the delivery point.</summary>
        public List<LotDto> GoodsIn { get; set; } = new();
        public List<LedgerDto> Ledger { get; set; } = new();

        /// <summary>Retail prices that differ from the recommended price, by product id.</summary>
        public Dictionary<string, long> Prices { get; set; } = new();

        public List<LotDto> Warehouse { get; set; } = new();
        public List<FixtureDto> Fixtures { get; set; } = new();
    }

    private sealed class CampaignDto
    {
        public string Id { get; set; } = "";
        public int End { get; set; }
    }

    private sealed class BrokenDto
    {
        public int Id { get; set; }
        public double Since { get; set; }
        public double Engineer { get; set; } = -1;
        public bool Spoiled { get; set; }
    }

    private sealed class LoanDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public long Principal { get; set; }
        public long Outstanding { get; set; }
        public double Apr { get; set; }
        public long Daily { get; set; }
        public int Taken { get; set; }
    }

    private sealed class EmployeeDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Role { get; set; } = "";
        public double Skill { get; set; }
        public double Reliability { get; set; }
        public double Morale { get; set; }
        public int Wage { get; set; }
        public string Shift { get; set; } = "early";
        public int Off1 { get; set; }
        public int Off2 { get; set; }
        public double Hours { get; set; }
        public long Paid { get; set; }
        public int Hired { get; set; }
        public int Training { get; set; } = -1;
        public bool Senior { get; set; }
        public int HolFrom { get; set; } = -1;
        public int HolUntil { get; set; } = -1;
    }

    private sealed class LedgerDto
    {
        public int Day { get; set; }
        public long[] Income { get; set; } = Array.Empty<long>();
        public long[] Expense { get; set; } = Array.Empty<long>();
        public int Transactions { get; set; }
        public int Customers { get; set; }
        public int UnitsSold { get; set; }
        public long CostOfSales { get; set; }
    }

    private sealed class LotDto
    {
        public string P { get; set; } = "";
        public int Q { get; set; }
        public int E { get; set; }
    }

    private sealed class FixtureDto
    {
        public int Id { get; set; }
        public List<FacingDto> Facings { get; set; } = new();
    }

    private sealed class FacingDto
    {
        public int Shelf { get; set; }
        public string P { get; set; } = "";
        public int F { get; set; }

        /// <summary>Pairs of quantity and expiry day.</summary>
        public List<int> Lots { get; set; } = new();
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

        /// <summary>Flat groups of integers: x, z, axis, palette index of the negative face and, from version 2, of the positive face.</summary>
        public List<int> Walls { get; set; } = new();

        /// <summary>Integers per wall in <see cref="Walls"/>: 4 in version 1 (stored as 0), 5 from version 2.</summary>
        public int WallStride { get; set; }

        /// <summary>Zone ids used, and base64 of one byte per tile: 0 = no zone, otherwise palette index + 1. Empty before version 2.</summary>
        public List<string> ZonePalette { get; set; } = new();

        public string ZoneTiles { get; set; } = "";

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

        // Zones: same scheme as floors.
        var zonePaletteIndex = new Dictionary<ZoneType, int>();
        var zones = new byte[b.WidthTiles * b.DepthTiles];
        for (int z = 0; z < b.DepthTiles; z++)
        {
            for (int x = 0; x < b.WidthTiles; x++)
            {
                ZoneType zone = b.GetZone(new TilePos(x, z));
                if (zone == ZoneType.None) continue;
                if (!zonePaletteIndex.TryGetValue(zone, out int p))
                {
                    p = bd.ZonePalette.Count;
                    zonePaletteIndex[zone] = p;
                    bd.ZonePalette.Add(ZoneInfo.Id(zone));
                }

                zones[z * b.WidthTiles + x] = (byte)(p + 1);
            }
        }

        if (bd.ZonePalette.Count > 0) bd.ZoneTiles = Convert.ToBase64String(zones);

        var wallPaletteIndex = new Dictionary<int, int>();
        int WallPalette(int material)
        {
            if (!wallPaletteIndex.TryGetValue(material, out int p))
            {
                p = bd.WallPalette.Count;
                wallPaletteIndex[material] = p;
                bd.WallPalette.Add(reg.WallMaterials[material].Id);
            }

            return p;
        }

        bd.WallStride = 5;
        foreach ((EdgePos e, WallSegment w) in b.Walls)
        {
            bd.Walls.Add(e.X);
            bd.Walls.Add(e.Z);
            bd.Walls.Add((int)e.Axis);
            bd.Walls.Add(WallPalette(w.NegativeFace));
            bd.Walls.Add(WallPalette(w.PositiveFace));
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

        dto.Game = SaveGame(sim);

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

    private static GameDto SaveGame(Simulation sim)
    {
        ProductCatalog catalog = sim.Registry.Products;
        var g = new GameDto
        {
            Day = sim.Clock.Day,
            Minute = sim.Clock.MinuteOfDay,
            Balance = sim.Finance.Balance,
            StartingMoney = sim.Settings.StartingMoneyPence,
            UnlimitedMoney = sim.Finance.UnlimitedMoney,
            WastedUnits = sim.Stock.WastedUnits,
            Reputation = sim.Customers.Reputation,
            Served = sim.Customers.ServedAllTime,
            Hours = new[] { sim.Customers.OpensAt, sim.Customers.ClosesAt, sim.Customers.SundayOpensAt, sim.Customers.SundayClosesAt },
        };

        g.Cleanliness = sim.Customers.Cleanliness;
        foreach (Staff.Employee e in sim.Staff.Employees)
        {
            g.Staff.Add(new EmployeeDto
            {
                Id = e.Id, Name = e.Name, Role = e.Role.ToString(), Skill = e.Skill, Reliability = e.Reliability, Morale = e.Morale,
                Wage = e.WagePence, Shift = e.Shift.Id, Off1 = (int)e.DayOff1, Off2 = (int)e.DayOff2, Hours = e.HoursWorked,
                Paid = e.WagesPaidPence, Hired = e.HiredOnDay, Training = e.TrainingUntilDay,
                Senior = e.Senior, HolFrom = e.HolidayFromDay, HolUntil = e.HolidayUntilDay,
            });
            // Stock in a stacker's hands goes back to the warehouse in the file.
            if (e.Job is not null)
            {
                foreach ((int _, int product, Stock.LotList lots) in e.Job.Load)
                    foreach (StockLot lot in lots.Lots) g.Warehouse.Add(new LotDto { P = catalog[product].Id, Q = lot.Qty, E = lot.ExpiryDay });
            }

            // A cage on its way from the lorry goes back to the delivery point.
            if (e.Haul is not null)
            {
                foreach ((int product, Stock.LotList lots) in e.Haul.Load)
                    foreach (StockLot lot in lots.Lots) g.GoodsIn.Add(new LotDto { P = catalog[product].Id, Q = lot.Qty, E = lot.ExpiryDay });
            }
        }

        g.FreeConstruction = sim.Construction.FreeConstruction;
        g.Loyalty = sim.Marketing.LoyaltyScheme;
        g.Members = sim.Marketing.Members;
        foreach (ActiveCampaign c in sim.Marketing.Campaigns) g.Campaigns.Add(new CampaignDto { Id = c.Def.Id, End = c.EndDay });
        g.ResearchDone.AddRange(sim.Research.Completed);
        g.ResearchDone.Sort(StringComparer.Ordinal);
        g.ResearchNow = sim.Research.Current?.Id;
        g.ResearchDays = sim.Research.DaysLeft;
        foreach (Operations.Breakdown b in sim.Maintenance.Broken.Values)
            g.Broken.Add(new BrokenDto { Id = b.ObjectId, Since = b.Since, Engineer = b.EngineerDueAt, Spoiled = b.Spoiled });
        g.SundayRules = sim.Customers.SundayTradingRules;
        g.Shoplifting = sim.Shoplifting;
        g.Breakdowns = !sim.Maintenance.Disabled;
        g.HomeDelivery = sim.HomeDelivery.Enabled;
        g.HomeDelivered = sim.HomeDelivery.DeliveredEver;
        for (int i = 0; i < catalog.Count; i++)
        {
            if (sim.Stock.PromotionOn(i) != Promotion.None) g.Promotions[catalog[i].Id] = (int)sim.Stock.PromotionOn(i);
            if (sim.Stock.SoldEver(i) == 0) continue;
            int[] week = sim.Stock.SalesWeek(i);
            var row = new long[week.Length + 1];
            for (int d = 0; d < week.Length; d++) row[d] = week[d];
            row[^1] = sim.Stock.SoldEver(i);
            g.Sales[catalog[i].Id] = row;
        }
        g.Market = sim.Market.Snapshot();
        g.DaysOverLimit = sim.Finance.DaysOverLimit;
        g.Bankrupt = sim.Finance.Bankrupt;
        foreach (Loan loan in sim.Finance.Loans)
        {
            g.Loans.Add(new LoanDto
            {
                Id = loan.Id, Name = loan.Name, Principal = loan.PrincipalPence, Outstanding = loan.OutstandingPence, Apr = loan.Apr,
                Daily = loan.DailyRepaymentPence, Taken = loan.TakenDay,
            });
        }

        // People in the store are not saved, so what is in their baskets goes back into stock in the file.
        foreach (Customers.BasketLine line in sim.Customers.ClearCustomers(returnBaskets: false))
            g.Warehouse.Add(new LotDto { P = catalog[line.Product].Id, Q = line.Qty, E = sim.Clock.Day + Math.Max(1, catalog[line.Product].ShelfLifeDays / 2) });
        foreach (DayLedger day in sim.Finance.History)
        {
            g.Ledger.Add(new LedgerDto
            {
                Day = day.Day, Income = (long[])day.Income.Clone(), Expense = (long[])day.Expense.Clone(),
                Transactions = day.Transactions, Customers = day.Customers, UnitsSold = day.UnitsSold, CostOfSales = day.CostOfSales,
            });
        }

        for (int i = 0; i < catalog.Count; i++)
        {
            if (sim.Stock.RetailPrice(i) != catalog[i].RrpPence) g.Prices[catalog[i].Id] = sim.Stock.RetailPrice(i);
            foreach (StockLot lot in sim.Stock.WarehouseLots(i).Lots) g.Warehouse.Add(new LotDto { P = catalog[i].Id, Q = lot.Qty, E = lot.ExpiryDay });
            foreach (StockLot lot in sim.Stock.GoodsInLots(i).Lots) g.GoodsIn.Add(new LotDto { P = catalog[i].Id, Q = lot.Qty, E = lot.ExpiryDay });
        }

        foreach (FixtureStock fixture in sim.Stock.Fixtures.Values)
        {
            var fd = new FixtureDto { Id = fixture.ObjectId };
            for (int shelf = 0; shelf < fixture.Shelves.Length; shelf++)
            {
                foreach (ShelfFacing f in fixture.Shelves[shelf])
                {
                    var facing = new FacingDto { Shelf = shelf, P = catalog[f.Product].Id, F = f.Facings };
                    foreach (StockLot lot in f.Stock.Lots)
                    {
                        facing.Lots.Add(lot.Qty);
                        facing.Lots.Add(lot.ExpiryDay);
                    }

                    fd.Facings.Add(facing);
                }
            }

            if (fd.Facings.Count > 0) g.Fixtures.Add(fd);
        }

        return g;
    }

    private static void LoadGame(GameDto g, Simulation sim, List<string> warnings)
    {
        ProductCatalog catalog = sim.Registry.Products;
        sim.Clock.Restore(g.Day, g.Minute);
        var history = new List<DayLedger>();
        foreach (LedgerDto l in g.Ledger)
        {
            var day = new DayLedger { Day = l.Day, Transactions = l.Transactions, Customers = l.Customers, UnitsSold = l.UnitsSold, CostOfSales = l.CostOfSales };
            Array.Copy(l.Income, day.Income, Math.Min(l.Income.Length, day.Income.Length));
            Array.Copy(l.Expense, day.Expense, Math.Min(l.Expense.Length, day.Expense.Length));
            history.Add(day);
        }

        sim.Finance.Restore(g.Balance, history);
        sim.Finance.UnlimitedMoney = g.UnlimitedMoney;
        var loans = new List<Loan>();
        foreach (LoanDto l in g.Loans)
        {
            loans.Add(new Loan
            {
                Id = l.Id, Name = l.Name, PrincipalPence = l.Principal, Apr = l.Apr, DailyRepaymentPence = l.Daily, TakenDay = l.Taken,
                OutstandingPence = l.Outstanding,
            });
        }

        sim.Finance.RestoreLoans(loans, g.DaysOverLimit, g.Bankrupt);
        sim.Construction.FreeConstruction = g.FreeConstruction;
        foreach ((string id, int promotion) in g.Promotions)
            if (catalog.TryGetIndex(id, out int offered) && Enum.IsDefined((Promotion)promotion)) sim.Stock.SetPromotion(offered, (Promotion)promotion);
        foreach ((string id, long[] row) in g.Sales)
        {
            if (!catalog.TryGetIndex(id, out int sold) || row.Length == 0) continue;
            var week = new int[row.Length - 1];
            for (int d = 0; d < week.Length; d++) week[d] = (int)row[d];
            sim.Stock.RestoreSales(sold, week, row[^1]);
        }

        var campaigns = new List<(string, int)>();
        foreach (CampaignDto c in g.Campaigns) campaigns.Add((c.Id, c.End));
        sim.Marketing.Restore(g.Loyalty, g.Members, campaigns);
        sim.Research.Restore(g.ResearchDone, g.ResearchNow, g.ResearchDays);
        var broken = new List<(int, double, double, bool)>();
        foreach (BrokenDto b in g.Broken) broken.Add((b.Id, b.Since, b.Engineer, b.Spoiled));
        sim.Maintenance.Restore(broken);
        sim.Maintenance.Disabled = !g.Breakdowns;
        sim.HomeDelivery.Enabled = g.HomeDelivery;
        sim.HomeDelivery.DeliveredEver = g.HomeDelivered;
        sim.Customers.SundayTradingRules = g.SundayRules;
        sim.Shoplifting = g.Shoplifting;
        if (g.Market is not null) sim.Market.Restore(g.Market);
        foreach (LotDto lot in g.GoodsIn)
            if (catalog.TryGetIndex(lot.P, out int arrived)) sim.Stock.GoodsInLots(arrived).Add(lot.Q, lot.E);
        sim.Stock.RestoreWasted(g.WastedUnits);
        sim.Customers.Reputation = Math.Clamp(g.Reputation, 0, 100);
        sim.Customers.ServedAllTime = g.Served;
        sim.Customers.Cleanliness = Math.Clamp(g.Cleanliness, 0, 100);
        foreach (EmployeeDto e in g.Staff)
        {
            if (!Enum.TryParse(e.Role, out Staff.StaffRole role))
            {
                warnings.Add($"{e.Name} was left out: this version has no job called '{e.Role}'.");
                continue;
            }

            sim.Staff.Restore(e.Id, e.Name, role, e.Skill, e.Reliability, e.Morale, e.Wage, e.Shift,
                (DayOfWeek)Math.Clamp(e.Off1, 0, 6), (DayOfWeek)Math.Clamp(e.Off2, 0, 6), e.Hours, e.Paid, e.Hired, e.Training,
                e.Senior, e.HolFrom, e.HolUntil);
        }

        if (g.Hours is { Length: 4 } h)
        {
            sim.Customers.OpensAt = h[0];
            sim.Customers.ClosesAt = h[1];
            sim.Customers.SundayOpensAt = h[2];
            sim.Customers.SundayClosesAt = h[3];
        }

        var missing = new HashSet<string>();
        foreach ((string id, long price) in g.Prices)
        {
            if (catalog.TryGetIndex(id, out int product)) sim.Stock.SetRetailPrice(product, price);
            else missing.Add(id);
        }

        foreach (LotDto lot in g.Warehouse)
        {
            if (catalog.TryGetIndex(lot.P, out int product)) sim.Stock.Receive(product, lot.Q, lot.E);
            else missing.Add(lot.P);
        }

        foreach (FixtureDto fd in g.Fixtures)
        {
            foreach (FacingDto f in fd.Facings)
            {
                if (!catalog.TryGetIndex(f.P, out int product))
                {
                    missing.Add(f.P);
                    continue;
                }

                // Facings that no longer fit (the product or the shelf changed size) are dropped; their stock goes to the warehouse.
                bool placed = sim.Stock.Allocate(fd.Id, f.Shelf, product, f.F).Ok;
                for (int i = 0; i + 1 < f.Lots.Count; i += 2)
                {
                    if (placed) sim.Stock.RestoreShelfStock(fd.Id, f.Shelf, product, f.Lots[i], f.Lots[i + 1]);
                    else sim.Stock.Receive(product, f.Lots[i], f.Lots[i + 1]);
                }

                if (!placed) warnings.Add($"'{catalog[product].DisplayName}' no longer fits its shelf and was moved to the warehouse.");
            }
        }

        foreach (string id in missing) warnings.Add($"The product '{id}' no longer exists and was removed.");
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
        // Zones (absent in version 1 saves)
        if (bd.ZoneTiles.Length > 0)
        {
            byte[] zones;
            try
            {
                zones = Convert.FromBase64String(bd.ZoneTiles);
            }
            catch (FormatException e)
            {
                throw new SaveFormatException("The save has unreadable zone data.", e);
            }

            if (zones.Length != bd.Width * bd.Depth) throw new SaveFormatException("The save has zone data of the wrong size.");
            for (int z = 0; z < bd.Depth; z++)
            {
                for (int x = 0; x < bd.Width; x++)
                {
                    int p = zones[z * bd.Width + x] - 1;
                    if (p < 0) continue;
                    if (p >= bd.ZonePalette.Count) throw new SaveFormatException("The save has zone data that refers to a missing zone.");
                    model.SetZoneRaw(new TilePos(x, z), ZoneInfo.FromId(bd.ZonePalette[p]));
                }
            }
        }

        int stride = bd.WallStride == 0 ? 4 : bd.WallStride;
        if (stride is not (4 or 5) || bd.Walls.Count % stride != 0) throw new SaveFormatException("The save has incomplete wall data.");
        int[] wallMap = MapPalette(bd.WallPalette, registry.WallMaterials, "wall material", warnings);
        for (int i = 0; i < bd.Walls.Count; i += stride)
        {
            int axis = bd.Walls[i + 2], p = bd.Walls[i + 3], q = stride == 5 ? bd.Walls[i + 4] : bd.Walls[i + 3];
            if (axis is < 0 or > 1 || p < 0 || p >= wallMap.Length || q < 0 || q >= wallMap.Length) throw new SaveFormatException("The save has invalid wall data.");
            var edge = new EdgePos(bd.Walls[i], bd.Walls[i + 1], (EdgeAxis)axis);
            if (!model.InPlot(edge))
            {
                warnings.Add($"A wall at {edge} was outside the plot and was removed.");
                continue;
            }

            // A wall whose material no longer exists keeps standing, using the first available material.
            int material = wallMap[p] >= 0 ? wallMap[p] : 0, other = wallMap[q] >= 0 ? wallMap[q] : 0;
            if (registry.WallMaterials.Count == 0) continue;
            model.SetWallRaw(edge, new WallSegment(material, other == material ? -1 : other));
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
        var settings = new GameSettings { PlotWidthTiles = bd.Width, PlotDepthTiles = bd.Depth };
        if (dto.Game is not null) settings = settings with { StartingMoneyPence = dto.Game.StartingMoney, UnlimitedMoney = dto.Game.UnlimitedMoney };
        var sim = new Simulation(registry, model, settings);
        if (dto.Game is not null) LoadGame(dto.Game, sim, warnings);
        sim.ApplyModifiers();
        return new LoadResult(sim, dto.Meta, warnings);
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
