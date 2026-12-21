using System;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Core.Economy;

/// <summary>What the building and everything in it cost to put there.</summary>
public static class BuildingValue
{
    /// <summary>Price of a square metre of extra land.</summary>
    public const long LandPencePerTile = 40_00;

    public static long Of(BuildingModel b)
    {
        long value = 0;
        DefinitionRegistry reg = b.Registry;
        for (int z = 0; z < b.DepthTiles; z++)
            for (int x = 0; x < b.WidthTiles; x++)
            {
                int floor = b.GetFloor(new TilePos(x, z));
                if (floor >= 0) value += reg.FloorMaterials[floor].CostPencePerTile;
            }

        foreach (WallSegment wall in b.Walls.Values) value += reg.WallMaterials[wall.MaterialIndex].CostPencePerSegment;
        foreach (PlacedOpening o in b.Openings.Values) value += b.DefOf(o).CostPence;
        foreach (PlacedObject o in b.Objects.Values) value += b.DefOf(o).CostPence;
        return value;
    }

    public static long LandCost(int extraTiles) => extraTiles * LandPencePerTile;
}

/// <summary>The bills that arrive every day whatever the takings.</summary>
public readonly record struct DailyOverheads(long RentPence, long RatesPence, long UtilitiesPence, long InsurancePence)
{
    public long Total => RentPence + RatesPence + UtilitiesPence + InsurancePence;

    /// <summary>Works the day's bills out from the plot, the building and what is plugged in.</summary>
    public static DailyOverheads For(BuildingModel b, double coolingFactor = 1.0)
    {
        int plot = b.WidthTiles * b.DepthTiles, indoor = 0, refrigeration = 0, powered = 0;
        for (int z = 0; z < b.DepthTiles; z++)
            for (int x = 0; x < b.WidthTiles; x++)
                if (b.HasIndoorFloor(new TilePos(x, z))) indoor++;
        foreach (PlacedObject o in b.Objects.Values)
        {
            EquipmentDef def = b.DefOf(o);
            if (def.Temperature != TemperatureClass.Ambient) refrigeration++;
            else if (def.Checkout != CheckoutKind.None) powered++;
        }

        if (indoor == 0) return new DailyOverheads(plot * 4L, 0, 0, 0);
        long rent = plot * 4L;                                   // ground rent: 4p a square metre a day
        long rates = indoor * 9L;                                // business rates on the building
        long utilities = 6_00 + indoor * 3L + (long)Math.Round(refrigeration * 1_90L * coolingFactor) + powered * 40L;
        long insurance = 4_00 + (long)Math.Round(Of(b) * 0.00012);
        return new DailyOverheads(rent, rates, utilities, insurance);
    }

    private static long Of(BuildingModel b) => BuildingValue.Of(b);
}
