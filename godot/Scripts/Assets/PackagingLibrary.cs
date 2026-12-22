using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using SupermarketTycoon.Core.Products;

namespace SupermarketTycoon.Assets;

/// <summary>
/// The packaging of every product: which pack model it uses, the label printed on it and the colours of the
/// pack, its cap and its contents. The designs are made by tools/generate_packaging.py. A product without a
/// design still works: it is drawn as a plain box in its own colour.
/// </summary>
public sealed class PackagingLibrary
{
    private const string TableFile = "res://Assets/Packaging/packaging.json";
    private const string LabelsFile = "res://Assets/Packaging/labels.webp";
    private const string PicturesFile = "res://Assets/Packaging/pictures.webp";

    /// <summary>The pack shapes. The names match the models in Assets/Models/Products.</summary>
    public static readonly string[] Shapes =
    {
        "box", "bottle", "can", "tin", "jar", "tub", "wine", "spirits", "pump", "squeezy", "spray", "aerosol", "tube", "carton", "jug", "bag", "pouch",
        "tray", "meal", "punnet", "produce", "round", "leafy", "broccoli", "bananas", "log", "biscuits", "loaf", "buns", "eggs", "sandwich", "herb",
        "sixpack", "cans", "rolls", "folded", "card",
    };

    private readonly int[] _shapes;
    private readonly int[] _cells;
    private Texture2D? _sheet;
    private int _columns = 1;
    private readonly Dictionary<int, Texture2D> _pictures = new();
    private readonly TextureLayered? _labels;
    private readonly ImageTexture _facts;

    private PackagingLibrary(int count, TextureLayered? labels, Image facts)
    {
        _shapes = new int[count];
        _cells = new int[count];
        _labels = labels;
        _facts = ImageTexture.CreateFromImage(facts);
    }

    /// <summary>Index into <see cref="Shapes"/> for a product.</summary>
    public int ShapeOf(int product) => _shapes[product];

    /// <summary>True for a plain box, which can stand for a whole stack.</summary>
    public static bool IsBlock(int shape) => shape == 0;

    /// <summary>True when the product has a printed design.</summary>
    public bool HasLabel(int product) => _labels is not null && _cells[product] >= 0;

    public static PackagingLibrary Load(IReadOnlyList<ProductDef> products)
    {
        // One column per product: pack colour, cap colour, contents colour, then the label (cell low, cell high, flags).
        Image facts = Image.CreateEmpty(Math.Max(1, products.Count), 4, false, Image.Format.Rgba8);
        var labels = ResourceLoader.Exists(LabelsFile) ? GD.Load<TextureLayered>(LabelsFile) : null;
        string json = FileAccess.GetFileAsString(TableFile);
        using JsonDocument? table = string.IsNullOrEmpty(json) ? null : JsonDocument.Parse(json);
        if (labels is null || table is null) GD.PushWarning("The packaging designs are missing: products are drawn as plain boxes.");

        var designs = new List<(int Shape, int Cell)>();
        for (int i = 0; i < products.Count; i++)
        {
            ProductDef p = products[i];
            int shape = 0, cell = -1;
            Color body = new(p.Color), cap = body.Darkened(0.4f), contents = body;
            float flags = 0;
            if (labels is not null && table is not null && table.RootElement.GetProperty("products").TryGetProperty(p.Id, out JsonElement design))
            {
                shape = Math.Max(0, Array.IndexOf(Shapes, design.GetProperty("shape").GetString()));
                cell = design.GetProperty("cell").GetInt32();
                body = new Color(design.GetProperty("body").GetString()!);
                cap = new Color(design.GetProperty("cap").GetString()!);
                contents = new Color(design.GetProperty("contents").GetString()!);
                flags = (design.GetProperty("flat").GetBoolean() ? 1 : 0) + (design.GetProperty("deep").GetBoolean() ? 2 : 0) + 4;
            }

            facts.SetPixel(i, 0, body);
            facts.SetPixel(i, 1, cap);
            facts.SetPixel(i, 2, contents);
            facts.SetPixel(i, 3, Color.Color8((byte)(Math.Max(0, cell) & 255), (byte)(Math.Max(0, cell) >> 8), (byte)flags, 255));
            designs.Add((shape, cell));
        }

        var library = new PackagingLibrary(products.Count, labels, facts);
        for (int i = 0; i < products.Count; i++) (library._shapes[i], library._cells[i]) = designs[i];
        if (table is not null && ResourceLoader.Exists(PicturesFile))
        {
            library._sheet = GD.Load<Texture2D>(PicturesFile);
            library._columns = table.RootElement.GetProperty("columns").GetInt32();
        }

        return library;
    }

    /// <summary>Gives the product shader the labels and colours.</summary>
    public void Apply(ShaderMaterial material)
    {
        material.SetShaderParameter("facts", _facts);
        if (_labels is not null) material.SetShaderParameter("labels", _labels);
    }

    /// <summary>The front of a pack as a small picture for menus, or null when the product has no design.</summary>
    public Texture2D? PictureOf(int product)
    {
        if (_sheet is null || _cells[product] < 0) return null;
        if (_pictures.TryGetValue(product, out Texture2D? known)) return known;
        const int size = 64;
        int cell = _cells[product];
        return _pictures[product] = new AtlasTexture { Atlas = _sheet, Region = new Rect2(cell % _columns * size, cell / _columns * size, size, size) };
    }
}
