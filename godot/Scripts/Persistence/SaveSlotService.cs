using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using SupermarketTycoon.Core.Persistence;

namespace SupermarketTycoon.Persistence;

/// <summary>What is in one save slot.</summary>
public sealed record SaveSlotInfo(int Slot, bool Exists, SaveMeta? Meta, string? Error);

/// <summary>Reads and writes save slot files in the user data folder (user://saves).</summary>
public static class SaveSlotService
{
    public const int SlotCount = 8;

    /// <summary>The slot the game saves to by itself.</summary>
    public const int AutosaveSlot = 0;

    private const string Extension = ".stsave";

    private static string Directory => ProjectSettings.GlobalizePath("user://saves");

    public static string PathOf(int slot) => Path.Combine(Directory, $"slot_{slot:00}{Extension}");

    public static IReadOnlyList<SaveSlotInfo> ListSlots(bool withAutosave = false)
    {
        var list = new List<SaveSlotInfo>(SlotCount + 1);
        for (int slot = withAutosave ? AutosaveSlot : 1; slot <= SlotCount; slot++)
        {
            string path = PathOf(slot);
            if (!File.Exists(path))
            {
                list.Add(new SaveSlotInfo(slot, false, null, null));
                continue;
            }

            try
            {
                list.Add(new SaveSlotInfo(slot, true, SaveSystem.ReadMeta(File.ReadAllBytes(path)), null));
            }
            catch (Exception e) when (e is SaveFormatException or IOException or UnauthorizedAccessException)
            {
                list.Add(new SaveSlotInfo(slot, true, null, e.Message));
            }
        }

        return list;
    }

    /// <summary>Writes a slot. The data goes to a temporary file first so a crash cannot corrupt an existing save.</summary>
    public static void Write(int slot, byte[] data)
    {
        System.IO.Directory.CreateDirectory(Directory);
        string path = PathOf(slot);
        string temp = path + ".tmp";
        File.WriteAllBytes(temp, data);
        File.Move(temp, path, overwrite: true);
    }

    public static byte[] Read(int slot) => File.ReadAllBytes(PathOf(slot));

    public static void Delete(int slot)
    {
        string path = PathOf(slot);
        if (File.Exists(path)) File.Delete(path);
    }
}
