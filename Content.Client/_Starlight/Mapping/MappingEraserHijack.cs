using Robust.Client.Placement;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Network.Messages;

namespace Content.Client._Starlight.Mapping;

/// <summary>
/// Makes the mapping editor's Delete tool also remove tiles: a click with no entity under the cursor
/// turns the tile there into space. A click on an entity still deletes the entity.
/// </summary>
public sealed partial class MappingEraserHijack : PlacementHijack
{
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IEntityManager _entities = default!;

    private readonly Func<EntityUid?> _getHoveredEntity;

    public MappingEraserHijack(Func<EntityUid?> getHoveredEntity)
    {
        IoCManager.InjectDependencies(this);
        _getHoveredEntity = getHoveredEntity;
    }

    public override bool HijackDeletion(EntityCoordinates coordinates)
    {
        // Returning false hands the click back to the eraser, which deletes the clicked entity.
        if (_getHoveredEntity() != null)
            return false;

        var maps = _entities.System<SharedMapSystem>();
        if (_entities.System<SharedTransformSystem>().GetGrid(coordinates) is not { } gridUid ||
            !_entities.TryGetComponent(gridUid, out MapGridComponent? grid) ||
            !maps.TryGetTileRef(gridUid, grid, coordinates, out var tileRef) ||
            tileRef.Tile.IsEmpty)
        {
            return false;
        }

        // The same request the placement manager sends when placing the Space tile.
        _net.ClientSendMessage(new MsgPlacement
        {
            PlaceType = PlacementManagerMessage.RequestPlacement,
            Align = "AlignTileAny",
            IsTile = true,
            TileType = Tile.Empty.TypeId,
            NetCoordinates = _entities.GetNetCoordinates(coordinates),
            DirRcv = Direction.South,
        });

        return true;
    }
}
