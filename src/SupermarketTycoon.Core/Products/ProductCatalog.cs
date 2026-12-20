using System;
using System.Collections.Generic;
using System.Text.Json;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Core.Products;

public enum BrandTier
{
    Budget,
    Standard,
    Premium,
    Branded,
}

/// <summary>A top-level department such as Soft Drinks or Frozen Food.</summary>
public sealed class DepartmentDef
{
    public required int Index { get; init; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required int Order { get; init; }

    /// <summary>The storage most of the department needs; individual products may differ.</summary>
    public required TemperatureClass Storage { get; init; }

    /// <summary>Indices into <see cref="ProductCatalog.Subgroups"/>.</summary>
    public List<int> Subgroups { get; } = new();

    /// <summary>Indices into <see cref="ProductCatalog.Products"/>.</summary>
    public List<int> Products { get; } = new();
}

/// <summary>A subgroup such as Cola or Baked Beans: the level at which shelf space is usually planned.</summary>
public sealed class SubgroupDef
{
    public required int Index { get; init; }
    public required string Name { get; init; }
    public required int Department { get; init; }
    public List<int> Products { get; } = new();
}

/// <summary>Static description of one stocked, priced, shelved product (a SKU).</summary>
public sealed class ProductDef
{
    public required int Index { get; init; }
    public required string Id { get; init; }

    /// <summary>Products with the same line are sizes of the same thing and substitute for each other.</summary>
    public required string Line { get; init; }

    public required string Name { get; init; }
    public required string Brand { get; init; }
    public required BrandTier Tier { get; init; }
    public required int Department { get; init; }
    public required int Subgroup { get; init; }
    public required string Package { get; init; }
    public required string Size { get; init; }
    public required int WidthMm { get; init; }
    public required int HeightMm { get; init; }
    public required int DepthMm { get; init; }

    /// <summary>How many can be stacked on top of each other on a shelf.</summary>
    public required int MaxStack { get; init; }

    /// <summary>Units in one wholesale case.</summary>
    public required int CaseSize { get; init; }

    /// <summary>Normal wholesale cost of one unit, in pence, before market movements.</summary>
    public required long BaseCostPence { get; init; }

    /// <summary>Recommended retail price of one unit, in pence.</summary>
    public required long RrpPence { get; init; }

    public required int ShelfLifeDays { get; init; }

    /// <summary>Relative demand: 1.0 is an average product.</summary>
    public required double BaseDemand { get; init; }

    /// <summary>0 to 1.</summary>
    public required double Quality { get; init; }

    public required string Barcode { get; init; }

    /// <summary>Pack colour as "#RRGGBB", used until products have their own models.</summary>
    public required string Color { get; init; }

    public required TemperatureClass Storage { get; init; }
    public bool AgeRestricted { get; init; }

    public string DisplayName => $"{Name} {Size}";
}

public sealed class ProductDataException : Exception
{
    public ProductDataException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>
/// Every product in the game, loaded from one JSON file per department. Products are addressed by a
/// dense index at run time and by their string id in save files.
/// </summary>
public sealed class ProductCatalog
{
    private readonly List<DepartmentDef> _departments = new();
    private readonly List<SubgroupDef> _subgroups = new();
    private readonly List<ProductDef> _products = new();
    private readonly Dictionary<string, int> _productById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _departmentById = new(StringComparer.Ordinal);
    private readonly HashSet<string> _barcodes = new(StringComparer.Ordinal);

    public IReadOnlyList<DepartmentDef> Departments => _departments;
    public IReadOnlyList<SubgroupDef> Subgroups => _subgroups;
    public IReadOnlyList<ProductDef> Products => _products;
    public int Count => _products.Count;

    public ProductDef this[int index] => _products[index];

    public bool TryGetIndex(string id, out int index) => _productById.TryGetValue(id, out index);

    public int IndexOf(string id) => _productById.TryGetValue(id, out int index) ? index : throw new KeyNotFoundException($"Unknown product '{id}'.");

    public bool TryGetDepartment(string id, out int index) => _departmentById.TryGetValue(id, out index);

    private sealed class FileDto
    {
        public string Department { get; set; } = "";
        public string Name { get; set; } = "";
        public int Order { get; set; }
        public string Storage { get; set; } = "Ambient";
        public List<string> Subgroups { get; set; } = new();
        public List<ProductDto> Products { get; set; } = new();
    }

    private sealed class ProductDto
    {
        public string Id { get; set; } = "";
        public string? Line { get; set; }
        public string Name { get; set; } = "";
        public string Brand { get; set; } = "";
        public string Tier { get; set; } = "standard";
        public string Subgroup { get; set; } = "";
        public string Package { get; set; } = "";
        public string Size { get; set; } = "";
        public int[] Dims { get; set; } = Array.Empty<int>();
        public int Stack { get; set; } = 1;
        public int Case { get; set; } = 1;
        public long Cost { get; set; }
        public long Rrp { get; set; }
        public int Life { get; set; }
        public double Demand { get; set; } = 0.5;
        public double Quality { get; set; } = 0.6;
        public string? Barcode { get; set; }
        public string Color { get; set; } = "#cccccc";
        public string? Storage { get; set; }
        public bool Age { get; set; }
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Adds one department file. Every problem is reported with the file name and the product id.</summary>
    public void AddDepartmentJson(string json, string source)
    {
        FileDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<FileDto>(json, JsonOptions);
        }
        catch (JsonException e)
        {
            throw new ProductDataException($"{source}: not valid JSON ({e.Message})", e);
        }

        if (dto is null || dto.Department.Length == 0) throw new ProductDataException($"{source}: no department id.");
        if (_departmentById.ContainsKey(dto.Department)) throw new ProductDataException($"{source}: department '{dto.Department}' is defined twice.");

        var department = new DepartmentDef
        {
            Index = _departments.Count,
            Id = dto.Department,
            Name = dto.Name.Length > 0 ? dto.Name : dto.Department,
            Order = dto.Order,
            Storage = ParseStorage(dto.Storage, source, dto.Department),
        };
        _departments.Add(department);
        _departmentById[department.Id] = department.Index;

        var subgroupByName = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string name in dto.Subgroups)
        {
            if (subgroupByName.ContainsKey(name)) throw new ProductDataException($"{source}: subgroup '{name}' is listed twice.");
            var subgroup = new SubgroupDef { Index = _subgroups.Count, Name = name, Department = department.Index };
            _subgroups.Add(subgroup);
            department.Subgroups.Add(subgroup.Index);
            subgroupByName[name] = subgroup.Index;
        }

        foreach (ProductDto p in dto.Products)
        {
            string where = $"{source}: product '{p.Id}'";
            if (p.Id.Length == 0) throw new ProductDataException($"{source}: a product has no id.");
            if (_productById.ContainsKey(p.Id)) throw new ProductDataException($"{where} is defined twice.");
            if (!subgroupByName.TryGetValue(p.Subgroup, out int subgroupIndex)) throw new ProductDataException($"{where} has unknown subgroup '{p.Subgroup}'.");
            if (p.Dims.Length != 3 || p.Dims[0] <= 0 || p.Dims[1] <= 0 || p.Dims[2] <= 0) throw new ProductDataException($"{where} needs three positive dimensions.");
            if (p.Case <= 0 || p.Stack <= 0) throw new ProductDataException($"{where} needs a positive case size and stack height.");
            if (p.Cost <= 0 || p.Rrp <= 0) throw new ProductDataException($"{where} needs a positive cost and price.");
            if (p.Life <= 0) throw new ProductDataException($"{where} needs a positive shelf life.");
            if (!Enum.TryParse(p.Tier, true, out BrandTier tier)) throw new ProductDataException($"{where} has unknown tier '{p.Tier}'.");

            string barcode = p.Barcode is { Length: > 0 } given ? given : MakeBarcode(_products.Count + 1);
            if (!IsValidEan13(barcode)) throw new ProductDataException($"{where} has an invalid barcode '{barcode}'.");
            if (!_barcodes.Add(barcode)) throw new ProductDataException($"{where} repeats the barcode {barcode}.");

            var product = new ProductDef
            {
                Index = _products.Count,
                Id = p.Id,
                Line = p.Line is { Length: > 0 } line ? line : p.Id,
                Name = p.Name,
                Brand = p.Brand,
                Tier = tier,
                Department = department.Index,
                Subgroup = subgroupIndex,
                Package = p.Package,
                Size = p.Size,
                WidthMm = p.Dims[0],
                HeightMm = p.Dims[1],
                DepthMm = p.Dims[2],
                MaxStack = p.Stack,
                CaseSize = p.Case,
                BaseCostPence = p.Cost,
                RrpPence = p.Rrp,
                ShelfLifeDays = p.Life,
                BaseDemand = p.Demand,
                Quality = Math.Clamp(p.Quality, 0, 1),
                Barcode = barcode,
                Color = p.Color,
                Storage = p.Storage is null ? department.Storage : ParseStorage(p.Storage, source, p.Id),
                AgeRestricted = p.Age,
            };
            _products.Add(product);
            _productById[product.Id] = product.Index;
            department.Products.Add(product.Index);
            _subgroups[subgroupIndex].Products.Add(product.Index);
        }
    }

    private static TemperatureClass ParseStorage(string text, string source, string what) =>
        Enum.TryParse(text, true, out TemperatureClass storage) ? storage : throw new ProductDataException($"{source}: '{what}' has unknown storage '{text}'.");

    /// <summary>A valid EAN-13 in a fictional range, for products that do not give one.</summary>
    public static string MakeBarcode(int sequence)
    {
        string body = "509998" + sequence.ToString("000000");
        return body + CheckDigit(body);
    }

    public static bool IsValidEan13(string code)
    {
        if (code.Length != 13) return false;
        foreach (char c in code)
            if (c is < '0' or > '9') return false;
        return CheckDigit(code[..12]) == code[12];
    }

    private static char CheckDigit(string body)
    {
        int total = 0;
        for (int i = 0; i < 12; i++) total += (body[i] - '0') * (i % 2 == 1 ? 3 : 1);
        return (char)('0' + (10 - total % 10) % 10);
    }
}
