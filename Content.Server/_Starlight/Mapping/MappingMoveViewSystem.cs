using Content.Server.Administration.Managers;
using Content.Shared._Starlight.Mapping;
using Content.Shared.Administration;

namespace Content.Server._Starlight.Mapping;

/// <summary>
/// Moves a mapper's entity to where they dragged the mapping editor's view.
/// </summary>
public sealed partial class MappingMoveViewSystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private SharedTransformSystem _xform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<MappingMoveViewEvent>(OnMoveView);
    }

    private void OnMoveView(MappingMoveViewEvent ev, EntitySessionEventArgs args)
    {
        if (!_admin.HasAdminFlag(args.SenderSession, AdminFlags.Mapping) ||
            args.SenderSession.AttachedEntity is not { } player ||
            !TryComp(player, out TransformComponent? xform) ||
            xform.MapID != ev.Target.MapId ||
            !float.IsFinite(ev.Target.Position.X) ||
            !float.IsFinite(ev.Target.Position.Y))
        {
            return;
        }

        _xform.SetMapCoordinates((player, xform), ev.Target);
    }
}
