using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Core.Tests;

/// <summary>Reads the game's own content files (godot/Data), so tests can run the real store without the engine.</summary>
internal static partial class GameContent
{
    private static string DataDirectory([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "godot", "Data"));

    public static DefinitionRegistry Registry()
    {
        string data = DataDirectory();
        var r = new DefinitionRegistry();
        string materials = Path.Combine(data, "Building", "materials.json");
        BuildingMaterialsLoader.Load(File.ReadAllText(materials), r, materials);

        foreach (Dictionary<string, string> f in Files(Path.Combine(data, "Equipment")).OrderBy(f => Int(f, "Category")).ThenBy(f => Int(f, "SortOrder")))
            r.AddEquipment(Equipment(f));
        foreach (Dictionary<string, string> f in Files(Path.Combine(data, "Openings")).OrderBy(f => Int(f, "SortOrder")))
        {
            r.AddOpening(new OpeningDef
            {
                Id = Text(f, "Id"), DisplayName = Text(f, "DisplayName"), Kind = (OpeningKind)Int(f, "Kind"), SpanTiles = Int(f, "SpanTiles", 1),
                ClearanceCells = Int(f, "ClearanceCells"), CostPence = Int(f, "CostPence"),
            });
        }

        foreach (string path in Directory.GetFiles(Path.Combine(data, "Products"), "*.json").Order(StringComparer.Ordinal))
            r.Products.AddDepartmentJson(File.ReadAllText(path), path);
        return r;
    }

    private static EquipmentDef Equipment(Dictionary<string, string> f)
    {
        float[] heights = Floats(f, "ShelfHeightsM"), depths = Floats(f, "ShelfDepthsM"), fronts = Floats(f, "ShelfFrontOffsetsM");
        float clear = Float(f, "ShelfClearHeightM"), top = Float(f, "ShelfTopM");
        var shelves = heights.Select((h, i) => new ShelfLevelDef(h, depths[Math.Min(i, depths.Length - 1)], fronts[Math.Min(i, fronts.Length - 1)],
            clear > 0 ? clear : (i + 1 < heights.Length ? heights[i + 1] - 0.05f : top) - h)).ToArray();
        int[] footprint = f.TryGetValue("FootprintCells", out string? size) ? Numbers(size).Skip(1).Select(n => (int)n).ToArray() : new[] { 4, 4 };
        return new EquipmentDef
        {
            Id = Text(f, "Id"), DisplayName = Text(f, "DisplayName"), Category = (BuildCategory)Int(f, "Category"),
            WidthCells = footprint[0], DepthCells = footprint[1], HeightM = Float(f, "HeightM", 1f),
            ClearanceCells = Int(f, "ClearanceCells"), BackClearanceCells = Int(f, "BackClearanceCells"),
            RequiresFloor = !f.TryGetValue("RequiresFloor", out string? floor) || floor == "true", Temperature = (TemperatureClass)Int(f, "Temperature"),
            CostPence = Int(f, "CostPence"), Shelves = shelves, ShelfWidthM = Float(f, "ShelfWidthM"), DoubleSided = Text(f, "DoubleSided") == "true",
            AllowedDepartments = f.TryGetValue("AllowedDepartments", out string? only) ? Quoted().Matches(only).Select(m => m.Groups[1].Value).ToArray() : Array.Empty<string>(),
            StorageCases = Int(f, "StorageCases"), Checkout = (CheckoutKind)Int(f, "Checkout"), ItemsPerMinute = Float(f, "ItemsPerMinute"),
            PaymentMinutes = Float(f, "PaymentMinutes"), MerchandisingBonus = Float(f, "MerchandisingBonus", 1f), StaffRest = Text(f, "StaffRest") == "true",
            DeliveryPoint = Text(f, "DeliveryPoint") == "true", ServedBy = Text(f, "ServedBy"),
        };
    }

    private static IEnumerable<Dictionary<string, string>> Files(string directory)
    {
        foreach (string path in Directory.GetFiles(directory, "*.tres").Order(StringComparer.Ordinal))
        {
            var values = new Dictionary<string, string>();
            foreach (string line in File.ReadAllLines(path))
            {
                int at = line.IndexOf(" = ", StringComparison.Ordinal);
                if (at > 0 && !line.StartsWith('[')) values[line[..at]] = line[(at + 3)..];
            }

            yield return values;
        }
    }

    [GeneratedRegex("\"([^\"]*)\"")]
    private static partial Regex Quoted();

    // The "2" of Vector2i and the "32" of PackedFloat32Array are matched too; callers skip the first number.
    [GeneratedRegex(@"\d+(\.\d+)?")]
    private static partial Regex Number();

    private static IEnumerable<float> Numbers(string s) => Number().Matches(s).Select(m => float.Parse(m.Value, CultureInfo.InvariantCulture));
    private static float[] Floats(Dictionary<string, string> f, string key) => f.TryGetValue(key, out string? v) ? Numbers(v).Skip(1).ToArray() : Array.Empty<float>();
    private static string Text(Dictionary<string, string> f, string key) => f.TryGetValue(key, out string? v) ? v.Trim('"') : "";
    private static float Float(Dictionary<string, string> f, string key, float otherwise = 0f) => f.TryGetValue(key, out string? v) ? float.Parse(v, CultureInfo.InvariantCulture) : otherwise;
    private static int Int(Dictionary<string, string> f, string key, int otherwise = 0) => (int)Float(f, key, otherwise);
}
