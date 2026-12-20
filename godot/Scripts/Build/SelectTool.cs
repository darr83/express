using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Build;

/// <summary>
/// The default tool. Click to select equipment or a door, drag equipment to move it, R to rotate,
/// Delete to remove, Ctrl+D to place another of the same.
/// </summary>
public sealed class SelectTool : BuildTool
{
    private const float DragThresholdPixels = 6f;

    private int _selectedObject;     // 0 = none
    private int _selectedOpening;    // 0 = none
    private int _hoverObject;

    // Drag-to-move state
    private bool _pressed;
    private bool _moving;
    private Vector2 _pressScreen;
    private Vector3 _grabOffset;     // from the object's centre to the grabbed point
    private CellPos _movePosition;
    private Rotation _moveRotation;
    private Vector3? _pointer;

    public override string Title => "Select";
    public override string Hint => "Click to select. Drag to move. R rotates, Delete removes, Ctrl+D duplicates.";

    public override void Deactivate()
    {
        StopMoving();
        Select(0, 0);
        SetHover(0);
    }

    public override void Refresh()
    {
        StopMoving();
        if (_selectedObject != 0 && !Building.Objects.ContainsKey(_selectedObject)) _selectedObject = 0;
        if (_selectedOpening != 0 && !Building.Openings.ContainsKey(_selectedOpening)) _selectedOpening = 0;
        _hoverObject = 0;
        Draw();
    }

    public override void PointerMoved(Vector3? ground, Vector2 screen)
    {
        _pointer = ground;
        if (_pressed && !_moving && _selectedObject != 0 && screen.DistanceTo(_pressScreen) > DragThresholdPixels)
            StartMoving();

        if (_moving)
        {
            if (ground is not null)
            {
                PlacedObject obj = Building.Objects[_selectedObject];
                _movePosition = CoordinateMapper.PositionCentredOn(Building.DefOf(obj), _moveRotation, ground.Value - _grabOffset);
            }
        }
        else if (!_pressed)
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

        if (obj is not null && (opening is null || obj.Value.Distance <= opening.Value.Distance))
        {
            Select(obj.Value.Object.Id, 0);
            _pressed = true;
            _pressScreen = screen;
            PlacedObject o = obj.Value.Object;
            Vector3 centre = CoordinateMapper.ObjectTransform(Building.DefOf(o), o.Position, o.Rotation).Origin;
            _grabOffset = ground is null ? Vector3.Zero : ground.Value - centre;
            // Grabbing the top of a tall object puts the ground point well behind it; keep the offset sensible.
            if (_grabOffset.Length() > 3f) _grabOffset = Vector3.Zero;
        }
        else if (opening is not null)
        {
            Select(0, opening.Value.Opening.Id);
        }
        else
        {
            Select(0, 0);
        }

        Draw();
    }

    public override void PrimaryReleased(Vector3? ground, Vector2 screen)
    {
        _pressed = false;
        if (!_moving) return;
        int id = _selectedObject;
        CellPos position = _movePosition;
        Rotation rotation = _moveRotation;
        StopMoving();
        PlacedObject obj = Building.Objects[id];
        if (obj.Position != position || obj.Rotation != rotation) Run(new MoveObjectCommand(id, position, rotation));
        Draw();
    }

    public override void Rotate()
    {
        if (_moving)
        {
            PlacedObject obj = Building.Objects[_selectedObject];
            EquipmentDef def = Building.DefOf(obj);
            Rotation next = _moveRotation.Next();
            _movePosition = CoordinateMapper.SnapForPlacement(Footprints.PositionAfterRotation(def, _movePosition, _moveRotation, next));
            _moveRotation = next;
        }
        else if (_selectedObject != 0)
        {
            PlacedObject obj = Building.Objects[_selectedObject];
            Rotation next = obj.Rotation.Next();
            CellPos position = CoordinateMapper.SnapForPlacement(Footprints.PositionAfterRotation(Building.DefOf(obj), obj.Position, obj.Rotation, next));
            Run(new MoveObjectCommand(obj.Id, position, next));
        }
        else if (_selectedOpening != 0)
        {
            // Flip which way the door faces: replace it with its mirror image as one undo step.
            PlacedOpening o = Building.Openings[_selectedOpening];
            var place = new PlaceOpeningCommand(o.DefIndex, o.Start, !o.Flipped);
            if (Run(new CompositeCommand("Flip door", new IBuildCommand[] { new RemoveOpeningCommand(o.Id), place })))
                _selectedOpening = place.OpeningId;
        }

        Draw();
    }

    public override void Delete()
    {
        if (_moving) StopMoving();
        if (_selectedObject != 0)
        {
            int id = _selectedObject;
            Select(0, 0);
            Run(new RemoveObjectCommand(id));
        }
        else if (_selectedOpening != 0)
        {
            int id = _selectedOpening;
            Select(0, 0);
            Run(new RemoveOpeningCommand(id));
        }

        Draw();
    }

    public override void Duplicate()
    {
        if (_selectedObject == 0 || _moving) return;
        PlacedObject obj = Building.Objects[_selectedObject];
        Controller.SetTool(new ObjectTool(obj.DefIndex, obj.Rotation));
    }

    public override bool Cancel()
    {
        if (_moving)
        {
            StopMoving();
            _pressed = false;
            Draw();
            return true;
        }

        if (_selectedObject == 0 && _selectedOpening == 0) return false;
        Select(0, 0);
        Draw();
        return true;
    }

    private void StartMoving()
    {
        PlacedObject obj = Building.Objects[_selectedObject];
        _moving = true;
        _movePosition = obj.Position;
        _moveRotation = obj.Rotation;
        Controller.Objects.SetObjectVisible(obj.Id, false);
    }

    private void StopMoving()
    {
        if (!_moving) return;
        _moving = false;
        Controller.Objects.SetObjectVisible(_selectedObject, true);
    }

    private void Select(int objectId, int openingId)
    {
        if (_selectedObject != 0) Controller.Objects.SetOverlay(_selectedObject, null);
        _selectedObject = objectId;
        _selectedOpening = openingId;
        if (_hoverObject == objectId) _hoverObject = 0;
        if (objectId != 0)
        {
            Controller.Objects.SetOverlay(objectId, Preview.OverlayMaterial(PreviewLayer.Selected));
            Controller.ShowMessage(Building.DefOf(Building.Objects[objectId]).DisplayName);
        }
        else if (openingId != 0)
        {
            Controller.ShowMessage(Building.DefOf(Building.Openings[openingId]).DisplayName);
        }
        else
        {
            Controller.ClearMessage();
        }
    }

    private void SetHover(int objectId)
    {
        if (objectId == _selectedObject) objectId = 0;
        if (objectId == _hoverObject) return;
        if (_hoverObject != 0 && _hoverObject != _selectedObject) Controller.Objects.SetOverlay(_hoverObject, null);
        _hoverObject = objectId;
        if (objectId != 0) Controller.Objects.SetOverlay(objectId, Preview.OverlayMaterial(Colors.White));
    }

    private void Draw()
    {
        Preview.Clear();
        if (_moving)
        {
            PlacedObject obj = Building.Objects[_selectedObject];
            EquipmentDef def = Building.DefOf(obj);
            PlacementResult result = PlacementValidator.CanPlaceObject(Building, def, _movePosition, _moveRotation, obj.Id);
            ObjectTool.DrawPlacement(Preview, Assets.Equipment(obj.DefIndex), def, _movePosition, _moveRotation, result.Ok);
            if (!result.Ok) Controller.ShowMessage(result.Message, isError: true);
            else Controller.ShowMessage(def.DisplayName);
        }
        else if (_selectedObject != 0)
        {
            PlacedObject obj = Building.Objects[_selectedObject];
            Preview.ShowRect(Building.FootprintOf(obj), PreviewLayer.Selected, 0.5f);
            Preview.ShowRect(Building.ClearanceOf(obj), PreviewLayer.Access, 0.25f);
            Preview.ShowRect(Building.BackClearanceOf(obj), PreviewLayer.Access, 0.25f);
        }
        else if (_selectedOpening != 0)
        {
            PlacedOpening o = Building.Openings[_selectedOpening];
            Preview.ShowRect(Building.DoorZoneOf(o), PreviewLayer.Selected, 0.4f);
        }
    }
}
