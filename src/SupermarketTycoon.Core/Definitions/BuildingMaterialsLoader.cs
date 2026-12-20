using System;
using System.Collections.Generic;
using System.Text.Json;

namespace SupermarketTycoon.Core.Definitions;

/// <summary>Reads floor and wall material definitions from JSON text.</summary>
public static class BuildingMaterialsLoader
{
    private sealed class FileDto
    {
        public List<FloorMaterialDef>? Floors { get; set; }
        public List<WallMaterialDef>? Walls { get; set; }
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Parses <paramref name="json"/> and adds its materials to <paramref name="registry"/>.</summary>
    /// <param name="sourceName">File name used in error messages.</param>
    public static void Load(string json, DefinitionRegistry registry, string sourceName = "building materials")
    {
        FileDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<FileDto>(json, Options);
        }
        catch (JsonException e)
        {
            throw new FormatException($"{sourceName}: invalid JSON ({e.Message})", e);
        }

        if (dto is null) throw new FormatException($"{sourceName}: file is empty.");

        foreach (FloorMaterialDef f in dto.Floors ?? new List<FloorMaterialDef>())
        {
            ValidateColor(f.Color, f.Id, sourceName);
            registry.FloorMaterials.Add(f);
        }

        foreach (WallMaterialDef w in dto.Walls ?? new List<WallMaterialDef>())
        {
            ValidateColor(w.Color, w.Id, sourceName);
            registry.WallMaterials.Add(w);
        }
    }

    private static void ValidateColor(string color, string id, string sourceName)
    {
        bool ok = color is { Length: 7 } && color[0] == '#';
        for (int i = 1; ok && i < 7; i++) ok = Uri.IsHexDigit(color[i]);
        if (!ok) throw new FormatException($"{sourceName}: material '{id}' has invalid colour '{color}', expected #RRGGBB.");
    }
}
