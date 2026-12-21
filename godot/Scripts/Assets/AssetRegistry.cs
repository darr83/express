using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Assets;

/// <summary>
/// Loads every content definition at start-up, hands the engine-independent part to the simulation's
/// <see cref="DefinitionRegistry"/> and keeps the presentation part (scenes, colours, meshes) indexed
/// the same way, so a simulation index can be turned straight into something to draw.
/// </summary>
public sealed class AssetRegistry
{
    private const string EquipmentDir = "res://Data/Equipment";
    private const string OpeningsDir = "res://Data/Openings";
    private const string MaterialsFile = "res://Data/Building/materials.json";
    private const string ProductsDir = "res://Data/Products";
    private const string WallScene = "res://Scenes/Fixtures/Buildings/wall_segment.tscn";

    private readonly List<EquipmentDefinition> _equipment = new();
    private readonly List<OpeningDefinition> _openings = new();
    private readonly List<Color> _floorColors = new();
    private readonly List<Color> _wallColors = new();
    private readonly List<Color> _productColors = new();
    private readonly List<int> _productShapes = new();

    private AssetRegistry()
    {
    }

    /// <summary>Definitions used by the simulation.</summary>
    public DefinitionRegistry Core { get; } = new();

    /// <summary>The 1 m wall segment mesh, taken from the Blender export.</summary>
    public Mesh WallMesh { get; private set; } = null!;

    public EquipmentDefinition Equipment(int index) => _equipment[index];
    public OpeningDefinition Opening(int index) => _openings[index];
    public Color FloorColor(int index) => _floorColors[index];
    public Color WallColor(int index) => _wallColors[index];

    /// <summary>Which surface pattern a floor finish is drawn with: 0 vinyl, 1 tile, 2 wood, 3 concrete, 4 paving, 5 tarmac.</summary>
    public float FloorPattern(int index)
    {
        string id = Core.FloorMaterials.All[index].Id;
        return id.StartsWith("tile") ? 1 : id.StartsWith("wood") ? 2 : id.StartsWith("concrete") ? 3 : id.StartsWith("paving") ? 4 : id.StartsWith("tarmac") ? 5 : 0;
    }

    /// <summary>Which surface pattern a wall finish is drawn with: 0 plaster, 1 brick, 2 cladding, 3 blockwork.</summary>
    public float WallPattern(int index)
    {
        string id = Core.WallMaterials.All[index].Id;
        return id.StartsWith("brick") ? 1 : id.StartsWith("cladding") ? 2 : id.StartsWith("block") ? 3 : 0;
    }

    /// <summary>Pack colour of a product, used for the simple pack shapes on the shelves.</summary>
    public Color ProductColor(int index) => _productColors[index];

    /// <summary>The pack shapes products are drawn with. The names match the models in Assets/Models/Products.</summary>
    public static readonly string[] PackShapes = { "box", "bottle", "can", "jar", "tub", "bag", "tray", "round" };

    /// <summary>Index into <see cref="PackShapes"/> for a product, worked out from its package type.</summary>
    public int ProductShape(int index) => _productShapes[index];

    private static int ShapeOf(string package)
    {
        string p = package;
        bool Has(string word) => p.Contains(word, StringComparison.Ordinal);
        if (Has("multi") || Has("pack_") || p is "pet_pouch_12" or "yoghurt_4" or "bin_bags") return 0;
        if (Has("bottle") || Has("milk") || p is "wine" or "spirits" or "squeezy" or "oil" or "wash_up" or "spray" or "toiletry") return 1;
        if (Has("can_") || Has("tin") || p is "aerosol") return 2;
        if (Has("jar") || p is "spice" or "formula") return 3;
        if (p is "pot" or "tub" or "yoghurt" or "cream" or "ice_cream" or "noodle") return 4;
        if (Has("bag") || p is "crisps" or "pouch" or "treats" or "litter" or "loaf" or "bakery_pack" or "herb") return 5;
        if (Has("tray") || p is "meat_large" or "ready_meal" or "punnet" or "sushi" or "bacon" or "pie") return 6;
        if (p is "loose" or "produce_large" or "egg_easter") return 7;
        return 0;
    }

    public static AssetRegistry Load()
    {
        var registry = new AssetRegistry();

        string json = FileAccess.GetFileAsString(MaterialsFile);
        if (string.IsNullOrEmpty(json)) throw new InvalidOperationException($"Could not read {MaterialsFile}.");
        BuildingMaterialsLoader.Load(json, registry.Core, MaterialsFile);
        foreach (FloorMaterialDef f in registry.Core.FloorMaterials.All) registry._floorColors.Add(new Color(f.Color));
        foreach (WallMaterialDef w in registry.Core.WallMaterials.All) registry._wallColors.Add(new Color(w.Color));

        foreach (EquipmentDefinition def in LoadAll<EquipmentDefinition>(EquipmentDir)
                     .OrderBy(d => d.Category).ThenBy(d => d.SortOrder).ThenBy(d => d.Id, StringComparer.Ordinal))
        {
            if (def.Scene is null) throw new InvalidOperationException($"Equipment '{def.Id}' has no scene.");
            registry.Core.AddEquipment(def.ToCore());
            registry._equipment.Add(def);
        }

        foreach (OpeningDefinition def in LoadAll<OpeningDefinition>(OpeningsDir)
                     .OrderBy(d => d.SortOrder).ThenBy(d => d.Id, StringComparer.Ordinal))
        {
            if (def.Scene is null) throw new InvalidOperationException($"Opening '{def.Id}' has no scene.");
            registry.Core.AddOpening(def.ToCore());
            registry._openings.Add(def);
        }

        // Products: one JSON file per department. Dropping a new file in the folder adds a department.
        foreach (string raw in DirAccess.GetFilesAt(ProductsDir).OrderBy(f => f, StringComparer.Ordinal))
        {
            if (!raw.EndsWith(".json", StringComparison.Ordinal)) continue;
            string path = $"{ProductsDir}/{raw}";
            registry.Core.Products.AddDepartmentJson(FileAccess.GetFileAsString(path), path);
        }

        foreach (Core.Products.ProductDef p in registry.Core.Products.Products)
        {
            registry._productColors.Add(new Color(p.Color));
            registry._productShapes.Add(ShapeOf(p.Package));
        }
        if (registry.Core.Products.Count == 0) GD.PushWarning($"No products found in {ProductsDir}.");

        registry.WallMesh = ExtractMesh(WallScene);
        return registry;
    }

    private static IEnumerable<T> LoadAll<T>(string directory) where T : Resource
    {
        string[] files = DirAccess.GetFilesAt(directory);
        if (files.Length == 0) GD.PushWarning($"No definitions found in {directory}.");

        foreach (string raw in files.OrderBy(f => f, StringComparer.Ordinal))
        {
            // In exported builds resources are listed with a ".remap" suffix.
            string file = raw.EndsWith(".remap", StringComparison.Ordinal) ? raw[..^6] : raw;
            if (!file.EndsWith(".tres", StringComparison.Ordinal) && !file.EndsWith(".res", StringComparison.Ordinal)) continue;
            string path = $"{directory}/{file}";
            if (ResourceLoader.Load(path) is T def) yield return def;
            else GD.PushError($"{path} is not a {typeof(T).Name}.");
        }
    }

    private static Mesh ExtractMesh(string scenePath)
    {
        var scene = GD.Load<PackedScene>(scenePath) ?? throw new InvalidOperationException($"Could not load {scenePath}.");
        Node instance = scene.Instantiate();
        try
        {
            MeshInstance3D? found = FindMesh(instance);
            return found?.Mesh ?? throw new InvalidOperationException($"{scenePath} contains no mesh.");
        }
        finally
        {
            instance.Free();
        }
    }

    private static MeshInstance3D? FindMesh(Node node)
    {
        if (node is MeshInstance3D mesh) return mesh;
        foreach (Node child in node.GetChildren())
        {
            MeshInstance3D? found = FindMesh(child);
            if (found is not null) return found;
        }

        return null;
    }
}
