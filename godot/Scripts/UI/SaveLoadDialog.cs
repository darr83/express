using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Persistence;

namespace SupermarketTycoon.UI;

/// <summary>The save and load window with its list of save slots.</summary>
public partial class SaveLoadDialog : Control
{
    public enum Mode
    {
        Save,
        Load,
    }

    private UIRoot _ui = null!;
    private Label _title = null!;
    private LineEdit _name = null!;
    private HBoxContainer _nameRow = null!;
    private VBoxContainer _slots = null!;
    private Mode _mode;

    public void Setup(UIRoot ui)
    {
        _ui = ui;
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;   // blocks clicks to the world while open

        var dim = new ColorRect { Color = new Color(0, 0, 0, 0.55f), MouseFilter = MouseFilterEnum.Ignore };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(centre);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(760, 0) };
        panel.AddThemeStyleboxOverride("panel", UIRoot.SolidPanel());
        centre.AddChild(panel);
        var margin = UIRoot.Margin(18, 14);
        panel.AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        margin.AddChild(column);

        _title = new Label();
        _title.AddThemeFontSizeOverride("font_size", 22);
        column.AddChild(_title);

        _nameRow = new HBoxContainer();
        _nameRow.AddThemeConstantOverride("separation", 8);
        _nameRow.AddChild(new Label { Text = "Store name" });
        _name = new LineEdit { SizeFlagsHorizontal = SizeFlags.ExpandFill, MaxLength = 40 };
        _nameRow.AddChild(_name);
        column.AddChild(_nameRow);

        _slots = new VBoxContainer();
        _slots.AddThemeConstantOverride("separation", 4);
        column.AddChild(_slots);

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddChild(UIRoot.MakeButton("Close", "Close this window (Esc)", Close));
        column.AddChild(buttons);
    }

    public void Open(Mode mode)
    {
        _mode = mode;
        _title.Text = mode == Mode.Save ? "Save store" : "Load store";
        _nameRow.Visible = mode == Mode.Save;
        _name.Text = GameRoot.Instance.StoreName;
        Refresh();
        Visible = true;
    }

    public void Close()
    {
        _name.ReleaseFocus();
        Visible = false;
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (!Visible || @event is not InputEventKey { Pressed: true, Keycode: Key.Escape }) return;
        Close();
        GetViewport().SetInputAsHandled();
    }

    private void Refresh()
    {
        foreach (Node child in _slots.GetChildren()) child.QueueFree();
        IReadOnlyList<SaveSlotInfo> slots = SaveSlotService.ListSlots(withAutosave: _mode == Mode.Load);
        foreach (SaveSlotInfo info in slots) _slots.AddChild(MakeRow(info));
    }

    private Control MakeRow(SaveSlotInfo info)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);

        string text, slot = info.Slot == SaveSlotService.AutosaveSlot ? "Autosave" : $"Slot {info.Slot}";
        if (!info.Exists) text = $"{slot}    Empty";
        else if (info.Meta is null) text = $"{slot}    Unreadable: {info.Error}";
        else
        {
            string when = info.Meta.SavedAtUtc.ToLocalTime().ToString("d MMM yyyy, HH:mm");
            text = $"{slot}    {info.Meta.Name}    {info.Meta.FloorTiles} m² floor, {info.Meta.Objects} items    {when}";
        }

        var main = new Button
        {
            Text = text,
            Alignment = HorizontalAlignment.Left,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 36),
            FocusMode = FocusModeEnum.None,
            ClipText = true,
            Disabled = _mode == Mode.Load && info.Meta is null,
            TooltipText = _mode == Mode.Save ? "Save here" : "Load this store",
        };
        main.Pressed += () => OnSlotChosen(info);
        row.AddChild(main);

        var delete = UIRoot.MakeButton("Delete", "Delete this save", () =>
            _ui.Confirm($"Delete {(info.Slot == SaveSlotService.AutosaveSlot ? "the autosave" : $"the save in slot {info.Slot}")}? This cannot be undone.", () =>
            {
                SaveSlotService.Delete(info.Slot);
                Refresh();
            }));
        delete.Disabled = !info.Exists;
        row.AddChild(delete);
        return row;
    }

    private void OnSlotChosen(SaveSlotInfo info)
    {
        if (_mode == Mode.Save)
        {
            if (info.Exists) _ui.Confirm($"Replace the save in slot {info.Slot}?", () => Save(info.Slot));
            else Save(info.Slot);
        }
        else
        {
            _ui.ConfirmDiscard("Load this store?", () => Load(info.Slot));
        }
    }

    private void Save(int slot)
    {
        string? error = GameRoot.Instance.SaveToSlot(slot, _name.Text);
        if (error is not null)
        {
            _ui.Notify(error);
            Refresh();
            return;
        }

        Close();
        _ui.ShowStatus($"Saved to slot {slot}");
    }

    private void Load(int slot)
    {
        (string? error, IReadOnlyList<string> warnings) = GameRoot.Instance.LoadFromSlot(slot);
        if (error is not null)
        {
            _ui.Notify(error);
            return;
        }

        Close();
        _ui.ShowStatus(slot == SaveSlotService.AutosaveSlot ? "Loaded the autosave" : $"Loaded slot {slot}");
        if (warnings.Count > 0)
            _ui.Notify("The store was loaded, but some things could not be restored:\n\n" + string.Join("\n", warnings));
    }
}
