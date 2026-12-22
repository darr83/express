using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Build;

/// <summary>
/// The default tool. Click to select equipment, a door or a window; Shift-click or drag a box to select
/// several pieces of equipment. A selection can be dragged, rotated (R), deleted, copied (Ctrl+C) and
/// duplicated (Ctrl+D) as one.
/// </summary>
public sealed class SelectTool : BuildTool
{
    private const float DragThresholdPixels = 6f;

    /// <summary>Access zones are only drawn for small selections, to keep big ones readable.</summary>
    private const int MaxAccessZonesShown = 8;

    private enum DragState
    {
        None,
        PressedOnObject,
        Moving,
        PressedOnGround,
        Boxing,
    }

    private readonly List<int> _selection = new();
    private int _selectedOpening;    // 0 = none
    private int _hoverObject;        // 0 = none

    private DragState _drag;

    /// <summary>True while a selection is being dragged to a new place.</summary>
    public bool IsMoving => _drag == DragState.Moving;
    private Vector2 _pressScreen;
    private Vector3 _pressGround;
    private Vector3 _pointerGround;
    private bool _additive;
    private int _pressedObject;
    private bool _collapseOnRelease;

    // While moving: where each selected object would be before the drag offset is applied.
    private readonly List<(int Id, CellPos Position, Rotation Rotation)> _moveBase = new();
    private CellPos _moveDelta;
    private bool _modelsHidden;      // the real models are hidden while ghosts stand in for them

    // The point a group turns about. Kept between rotations so that four quarter turns end where they began.
    private CellPos? _pivot;

    public override string Title => "Select";
    public override string Hint => "Click or drag a box to select, Shift adds. Drag to move. R rotates, Delete removes, Ctrl+C / Ctrl+V copy, Ctrl+D duplicates.";

    /// <summary>Ids of the selected equipment, in the order it was selected.</summary>
    public IReadOnlyList<int> Selection => _selection;

    /// <summary>Selects one object, as if it had been clicked.</summary>
    public void SelectObject(int id) => SetSelection(new[] { id }, 0);

    public override void Deactivate()
    {
        StopMoving();
        _drag = DragState.None;
        SetSelection(System.Array.Empty<int>(), 0);
        SetHover(0);
    }

    public override void Refresh()
    {
        StopMoving();
        _drag = DragState.None;
        _pivot = null;
        _hoverObject = 0;
        var alive = new List<int>(_selection.Count);
        foreach (int id in _selection)
            if (Building.Objects.ContainsKey(id)) alive.Add(id);
        int opening = _selectedOpening != 0 && Building.Openings.ContainsKey(_selectedOpening) ? _selectedOpening : 0;
        // Objects restored by undo have fresh models, so the highlights are applied again.
        SetSelection(alive, opening, announce: false);
        Draw();
    }

    public override void PointerMoved(Vector3? ground, Vector2 screen)
    {
        if (ground is not null) _pointerGround = ground.Value;
        bool draggedFarEnough = screen.DistanceTo(_pressScreen) > DragThresholdPixels;

        if (_drag == DragState.PressedOnObject && draggedFarEnough) StartMoving();
        else if (_drag == DragState.PressedOnGround && draggedFarEnough) _drag = DragState.Boxing;

        if (_drag == DragState.Moving)
        {
            const float cell = GridConstants.CellSize;
            _moveDelta = CoordinateMapper.SnapForPlacement(new CellPos(
                Mathf.RoundToInt((_pointerGround.X - _pressGround.X) / cell),
                Mathf.RoundToInt((_pointerGround.Z - _pressGround.Z) / cell)));
        }
        else if (_drag == DragState.None)
        {
            (Vector3 origin, Vector3 direction) = Controller.Camera.Ray(screen);
            SetHover(Controller.Objects.Pick(origin, direction)?.Object.Id ?? 0);
        }

        Draw();
    }

    public override void PrimaryPressed(Vector3? ground, Vector2 screen)
    {
        (Vector3 origin, Vector3 direction) = Controller.Camera.Ray(screen);
        (PlacedObject Object, float Distance)? obj = Controller.Objects.Pick(origin, direction);
        (PlacedOpening Opening, float Distance)? opening = Controller.Walls.Pick(origin, direction);

        _pressScreen = screen;
        _pressGround = ground ?? _pointerGround;
        _pointerGround = _pressGround;
        _additive = Controller.AddToSelection;
        _collapseOnRelease = false;
        _drag = DragState.None;

        if (obj is not null && (opening is null || obj.Value.Distance <= opening.Value.Distance))
        {
            int id = obj.Value.Object.Id;
            _pressedObject = id;
            bool wasSelected = _selection.Contains(id);
            if (_additive)
            {
                var next = new List<int>(_selection);
                if (wasSelected) next.Remove(id);
                else next.Add(id);
                SetSelection(next, 0);
                if (!wasSelected) _drag = DragState.PressedOnObject;
            }
            else
            {
                // Pressing one of several selected objects keeps the group so that it can be dragged;
                // if it turns out to be a plain click, the selection becomes just that object.
                if (!wasSelected) SetSelection(new[] { id }, 0);
                else _collapseOnRelease = _selection.Count > 1;
                _drag = DragState.PressedOnObject;
            }
        }
        else if (opening is not null)
        {
            SetSelection(System.Array.Empty<int>(), opening.Value.Opening.Id);
        }
        else
        {
            _drag = DragState.PressedOnGround;
        }

        Draw();
    }

    public override void PrimaryReleased(Vector3? ground, Vector2 screen)
    {
        if (ground is not null) _pointerGround = ground.Value;
        DragState state = _drag;
        _drag = DragState.None;

        switch (state)
        {
            case DragState.Moving:
                var targets = Targets();
                CellPos delta = _moveDelta;
                StopMoving();
                if (Run(new TransformObjectsCommand(targets)) && _pivot is { } pivot)
                    _pivot = new CellPos(pivot.X + delta.X, pivot.Z + delta.Z);
                break;

            case DragState.PressedOnObject:
                if (_collapseOnRelease) SetSelection(new[] { _pressedObject }, 0);
                break;

            case DragState.PressedOnGround:
                if (!_additive) SetSelection(System.Array.Empty<int>(), 0);
                break;

            case DragState.Boxing:
                SelectInBox();
                break;
        }

        Draw();
    }

    public override void Rotate()
    {
        if (_drag == DragState.Moving)
        {
            List<(int, CellPos, Rotation)> turned = Turned(_moveBase);
            _moveBase.Clear();
            _moveBase.AddRange(turned);
        }
        else if (_selection.Count > 0)
        {
            Run(new TransformObjectsCommand(Turned(CurrentPlaces())));
        }
        else if (_selectedOpening != 0)
        {
            // Flip which way it faces: replace it with its mirror image as one undo step.
            PlacedOpening o = Building.Openings[_selectedOpening];
            var place = new PlaceOpeningCommand(o.DefIndex, o.Start, !o.Flipped);
            string what = Building.DefOf(o).Kind == OpeningKind.Window ? "Flip window" : "Flip door";
            if (Run(new CompositeCommand(what, new IBuildCommand[] { new RemoveOpeningCommand(o.Id), place })))
                _selectedOpening = place.OpeningId;
        }

        Draw();
    }

    public override void Delete()
    {
        StopMoving();
        _drag = DragState.None;
        if (_selection.Count > 0)
        {
            var commands = new List<IBuildCommand>(_selection.Count);
            foreach (int id in _selection) commands.Add(new RemoveObjectCommand(id));
            SetSelection(System.Array.Empty<int>(), 0);
            Run(commands.Count == 1 ? commands[0] : new CompositeCommand($"Remove {commands.Count} objects", commands));
        }
        else if (_selectedOpening != 0)
        {
            int id = _selectedOpening;
            SetSelection(System.Array.Empty<int>(), 0);
            Run(new RemoveOpeningCommand(id));
        }

        Draw();
    }

    public override void Copy()
    {
        ObjectGroup? group = ObjectGroup.FromObjects(Building, _selection);
        if (group is null)
        {
            Controller.ShowMessage("Select some equipment to copy", isError: true);
            return;
        }

        Controller.Clipboard = group;
        Controller.ShowMessage(group.Items.Count == 1 ? "Copied 1 item. Ctrl+V to paste." : $"Copied {group.Items.Count} items. Ctrl+V to paste.");
    }

    public override void Duplicate()
    {
        if (_drag != DragState.None || _selection.Count == 0) return;
        if (_selection.Count == 1)
        {
            PlacedObject obj = Building.Objects[_selection[0]];
            Controller.SetTool(new ObjectTool(obj.DefIndex, obj.Rotation));
        }
        else if (ObjectGroup.FromObjects(Building, _selection) is { } group)
        {
            Controller.SetTool(new PasteTool(group));
        }
    }

    public override bool Cancel()
    {
        if (_drag is DragState.Moving or DragState.Boxing)
        {
            StopMoving();
            _drag = DragState.None;
            Draw();
            return true;
        }

        _drag = DragState.None;
        if (_selection.Count == 0 && _selectedOpening == 0) return false;
        SetSelection(System.Array.Empty<int>(), 0);
        Draw();
        return true;
    }

    // ---- moving ----

    private void StartMoving()
    {
        _drag = DragState.Moving;
        _moveDelta = new CellPos(0, 0);
        _moveBase.Clear();
        _moveBase.AddRange(CurrentPlaces());
        _modelsHidden = true;
        foreach (int id in _selection) Controller.Objects.SetObjectVisible(id, false);
    }

    /// <summary>Ends a drag without applying it and shows the real models again.</summary>
    private void StopMoving()
    {
        if (_drag == DragState.Moving) _drag = DragState.None;
        if (!_modelsHidden) return;
        _modelsHidden = false;
        foreach (int id in _selection) Controller.Objects.SetObjectVisible(id, true);
    }

    private List<(int Id, CellPos Position, Rotation Rotation)> CurrentPlaces()
    {
        var places = new List<(int, CellPos, Rotation)>(_selection.Count);
        foreach (int id in _selection)
        {
            PlacedObject o = Building.Objects[id];
            places.Add((id, o.Position, o.Rotation));
        }

        return places;
    }

    /// <summary>Where the dragged objects are right now: the base arrangement shifted by the drag.</summary>
    private List<(int Id, CellPos Position, Rotation Rotation)> Targets()
    {
        var targets = new List<(int, CellPos, Rotation)>(_moveBase.Count);
        foreach ((int id, CellPos position, Rotation rotation) in _moveBase)
            targets.Add((id, new CellPos(position.X + _moveDelta.X, position.Z + _moveDelta.Z), rotation));
        return targets;
    }

    /// <summary>The arrangement after a quarter turn: one object about its own centre, a group about its middle.</summary>
    private List<(int, CellPos, Rotation)> Turned(List<(int Id, CellPos Position, Rotation Rotation)> places)
    {
        var turned = new List<(int, CellPos, Rotation)>(places.Count);
        if (places.Count == 1)
        {
            (int id, CellPos position, Rotation rotation) = places[0];
            EquipmentDef def = Building.DefOf(Building.Objects[id]);
            Rotation next = rotation.Next();
            turned.Add((id, CoordinateMapper.SnapForPlacement(Footprints.PositionAfterRotation(def, position, rotation, next)), next));
            return turned;
        }

        CellPos pivot = _pivot ??= MiddleOf(places);
        foreach ((int id, CellPos position, Rotation rotation) in places)
        {
            (CellPos p, Rotation r) = Footprints.RotateAbout(Building.DefOf(Building.Objects[id]), position, rotation, pivot);
            turned.Add((id, p, r));
        }

        return turned;
    }

    private CellPos MiddleOf(List<(int Id, CellPos Position, Rotation Rotation)> places)
    {
        int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
        foreach ((int id, CellPos position, Rotation rotation) in places)
        {
            (int w, int d) = Footprints.Size(Building.DefOf(Building.Objects[id]), rotation);
            minX = Mathf.Min(minX, position.X);
            minZ = Mathf.Min(minZ, position.Z);
            maxX = Mathf.Max(maxX, position.X + w);
            maxZ = Mathf.Max(maxZ, position.Z + d);
        }

        return CoordinateMapper.SnapForPlacement(new CellPos((minX + maxX) / 2, (minZ + maxZ) / 2));
    }

    // ---- selection ----

    private void SelectInBox()
    {
        const float cell = GridConstants.CellSize;
        float x0 = Mathf.Min(_pressGround.X, _pointerGround.X) / cell, x1 = Mathf.Max(_pressGround.X, _pointerGround.X) / cell;
        float z0 = Mathf.Min(_pressGround.Z, _pointerGround.Z) / cell, z1 = Mathf.Max(_pressGround.Z, _pointerGround.Z) / cell;

        var next = _additive ? new List<int>(_selection) : new List<int>();
        foreach (PlacedObject o in Building.Objects.Values)
        {
            CellRect r = Building.FootprintOf(o);
            if (r.X < x1 && r.MaxX > x0 && r.Z < z1 && r.MaxZ > z0 && !next.Contains(o.Id)) next.Add(o.Id);
        }

        SetSelection(next, 0);
    }

    private void SetSelection(IReadOnlyList<int> objectIds, int openingId, bool announce = true)
    {
        foreach (int id in _selection) Controller.Objects.SetOverlay(id, null);
        // The list may be the caller's own copy of the selection, so it is copied before the clear.
        var next = new List<int>(objectIds);
        bool changed = next.Count != _selection.Count;
        for (int i = 0; !changed && i < next.Count; i++) changed = next[i] != _selection[i];
        if (changed) _pivot = null;

        _selection.Clear();
        _selection.AddRange(next);
        _selectedOpening = openingId;
        if (_selection.Contains(_hoverObject)) _hoverObject = 0;
        foreach (int id in _selection) Controller.Objects.SetOverlay(id, Preview.OverlayMaterial(PreviewLayer.Selected));
        if (announce) Announce();
    }

    private void Announce()
    {
        if (_selection.Count == 1) Controller.ShowMessage(Building.DefOf(Building.Objects[_selection[0]]).DisplayName);
        else if (_selection.Count > 1) Controller.ShowMessage($"{_selection.Count} items selected");
        else if (_selectedOpening != 0) Controller.ShowMessage(Building.DefOf(Building.Openings[_selectedOpening]).DisplayName);
        else Controller.ClearMessage();
    }

    private void SetHover(int objectId)
    {
        if (_selection.Contains(objectId)) objectId = 0;
        if (objectId == _hoverObject) return;
        if (_hoverObject != 0 && !_selection.Contains(_hoverObject)) Controller.Objects.SetOverlay(_hoverObject, null);
        _hoverObject = objectId;
        if (objectId != 0) Controller.Objects.SetOverlay(objectId, Preview.OverlayMaterial(Colors.White));
    }

    // ---- drawing ----

    private void Draw()
    {
        Preview.Clear();
        if (_drag == DragState.Moving)
        {
            var targets = Targets();
            PlacementResult result = new TransformObjectsCommand(targets).Validate(Building);
            bool valid = result.Ok || result.Error == PlacementError.NothingToDo;
            Color tint = valid ? PreviewLayer.Valid : PreviewLayer.Invalid;
            foreach ((int id, CellPos position, Rotation rotation) in targets)
            {
                PlacedObject obj = Building.Objects[id];
                EquipmentDef def = Building.DefOf(obj);
                Preview.ShowGhost(Assets.Equipment(obj.DefIndex).Scene!, CoordinateMapper.ObjectTransform(def, position, rotation), tint);
                Preview.ShowRect(Footprints.Footprint(def, position, rotation), tint, 0.5f);
                if (targets.Count > MaxAccessZonesShown) continue;
                Preview.ShowRect(Footprints.Clearance(def, position, rotation), PreviewLayer.Access, 0.28f);
                Preview.ShowRect(Footprints.BackClearance(def, position, rotation), PreviewLayer.Access, 0.28f);
            }

            if (!valid) Controller.ShowMessage(result.Message, isError: true);
            else Announce();
            return;
        }

        foreach (int id in _selection)
        {
            PlacedObject obj = Building.Objects[id];
            Preview.ShowRect(Building.FootprintOf(obj), PreviewLayer.Selected, 0.5f);
            if (_selection.Count > MaxAccessZonesShown) continue;
            Preview.ShowRect(Building.ClearanceOf(obj), PreviewLayer.Access, 0.25f);
            Preview.ShowRect(Building.BackClearanceOf(obj), PreviewLayer.Access, 0.25f);
        }

        if (_selectedOpening != 0)
        {
            PlacedOpening o = Building.Openings[_selectedOpening];
            CellRect zone = Building.DoorZoneOf(o);
            if (zone.IsEmpty)
            {
                // A window keeps nothing clear, so mark the stretch of wall it sits in instead.
                int span = Building.DefOf(o).SpanTiles;
                const int n = GridConstants.CellsPerTile;
                zone = o.Start.Axis == EdgeAxis.X
                    ? new CellRect(o.Start.X * n, o.Start.Z * n - 1, span * n, 2)
                    : new CellRect(o.Start.X * n - 1, o.Start.Z * n, 2, span * n);
            }

            Preview.ShowRect(zone, PreviewLayer.Selected, 0.4f);
        }

        if (_drag == DragState.Boxing) Preview.ShowWorldRect(_pressGround, _pointerGround, PreviewLayer.Selected);
    }
}
