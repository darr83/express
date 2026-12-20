using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using SupermarketTycoon.Core.Construction;

namespace SupermarketTycoon.Persistence;

/// <summary>
/// Reads and writes blueprint files in the user data folder (user://blueprints). They are plain JSON,
/// independent of any save, so a design can be reused in every store.
/// </summary>
public static class BlueprintService
{
    private const string Extension = ".stblueprint";

    private static string Directory => ProjectSettings.GlobalizePath("user://blueprints");

    /// <summary>All saved blueprints, by name.</summary>
    public static IReadOnlyList<Blueprint> List()
    {
        var list = new List<Blueprint>();
        if (!System.IO.Directory.Exists(Directory)) return list;
        foreach (string path in System.IO.Directory.GetFiles(Directory, "*" + Extension))
        {
            try
            {
                if (Blueprint.FromJson(File.ReadAllText(path)) is { } blueprint) list.Add(blueprint);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                GD.PushWarning($"Could not read blueprint {path}: {e.Message}");
            }
        }

        return list.OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static bool Exists(string name) => File.Exists(PathOf(name));

    /// <summary>Saves a blueprint under its name, replacing any with the same name. Returns an error message or null.</summary>
    public static string? Save(Blueprint blueprint)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            string path = PathOf(blueprint.Name), temp = path + ".tmp";
            File.WriteAllText(temp, blueprint.ToJson());
            File.Move(temp, path, overwrite: true);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"The blueprint could not be saved: {e.Message}";
        }
    }

    public static void Delete(string name)
    {
        string path = PathOf(name);
        if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>A file name that is safe on Windows for any blueprint name.</summary>
    private static string PathOf(string name)
    {
        var safe = new StringBuilder();
        foreach (char c in name.Trim().ToLowerInvariant())
            safe.Append(char.IsLetterOrDigit(c) ? c : '_');
        if (safe.Length == 0) safe.Append("blueprint");
        return Path.Combine(Directory, safe + Extension);
    }
}
