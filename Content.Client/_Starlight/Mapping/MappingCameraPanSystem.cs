using System.Numerics;
using Content.Shared._Starlight.Mapping;
using Content.Shared.Camera;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._Starlight.Mapping;

/// <summary>
/// Drags the mapping editor's view with the middle mouse button. While dragging, only the client's view moves, through
/// the eye offset, so it follows the cursor smoothly. On release the server moves the mapper's entity to the view
/// centre, so what loads around the entity follows, and the offset is dropped once the entity gets there.
/// </summary>
public sealed partial class MappingCameraPanSystem : EntitySystem
{
    /// <summary>How far, in pixels, the cursor has to move before a press counts as a drag rather than a click.</summary>
    private const float DragThreshold = 4f;

    /// <summary>How close the entity has to get to the view centre before the offset is dropped.</summary>
    private const float ArrivedDistance = 0.05f;

    /// <summary>How long to wait for the server to move the entity before dropping the offset anyway.</summary>
    private static readonly TimeSpan ArrivalTimeout = TimeSpan.FromSeconds(1);

    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _xform = default!;

    private bool _dragging;
    private bool _moved;
    private ScreenCoordinates _start;
    private ScreenCoordinates _last;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MappingCameraPanComponent, GetEyeOffsetEvent>(OnGetEyeOffset);
    }

    /// <summary>Starts dragging the view from where the cursor is.</summary>
    public void StartDrag()
    {
        if (_player.LocalEntity is not { } player)
            return;

        // Starting again before the entity caught up with the last drag carries on from where the view is now.
        var pan = EnsureComp<MappingCameraPanComponent>(player);
        if (pan.ReleasedAt == null || pan.Target.MapId != _xform.GetMapId(player))
            pan.Target = _xform.GetMapCoordinates(player);

        pan.ReleasedAt = null;
        _dragging = true;
        _moved = false;
        _start = _last = _input.MouseScreenPosition;
    }

    /// <summary>Ends the drag. Returns false if the cursor barely moved, meaning it was a click.</summary>
    public bool EndDrag()
    {
        if (!_dragging)
            return false;

        _dragging = false;
        if (_player.LocalEntity is not { } player || !TryComp(player, out MappingCameraPanComponent? pan))
            return _moved;

        if (!_moved)
        {
            RemComp(player, pan);
            return false;
        }

        pan.ReleasedAt = _timing.RealTime;
        RaiseNetworkEvent(new MappingMoveViewEvent(pan.Target));
        return true;
    }

    /// <summary>Drops any drag and puts the view back on the entity.</summary>
    public void Cancel()
    {
        _dragging = false;
        if (_player.LocalEntity is { } player)
            RemComp<MappingCameraPanComponent>(player);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_player.LocalEntity is not { } player || !TryComp(player, out MappingCameraPanComponent? pan))
            return;

        if (pan.Target.MapId != _xform.GetMapId(player))
        {
            Cancel();
            return;
        }

        if (!_dragging)
        {
            var arrived = (_xform.GetWorldPosition(player) - pan.Target.Position).Length() < ArrivedDistance;
            if (arrived || pan.ReleasedAt is not { } released || _timing.RealTime - released > ArrivalTimeout)
                RemComp(player, pan);
            return;
        }

        var mouse = _input.MouseScreenPosition;
        if (!_moved && (mouse.Position - _start.Position).Length() > DragThreshold)
            _moved = true;

        // The world point that was under the cursor last frame stays under it.
        var from = _eye.PixelToMap(_last);
        var to = _eye.PixelToMap(mouse);
        _last = mouse;
        if (from.MapId != pan.Target.MapId || to.MapId != pan.Target.MapId)
            return;

        pan.Target = pan.Target.Offset(from.Position - to.Position);
    }

    private void OnGetEyeOffset(Entity<MappingCameraPanComponent> ent, ref GetEyeOffsetEvent args)
    {
        if (ent.Comp.Target.MapId == _xform.GetMapId(ent.Owner))
            args.Offset += ent.Comp.Target.Position - _xform.GetWorldPosition(ent.Owner);
    }
}
