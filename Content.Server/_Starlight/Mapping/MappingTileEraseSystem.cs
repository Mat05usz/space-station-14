using Content.Server.Administration.Managers;
using Content.Shared._Starlight.Mapping;
using Content.Shared.Administration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server._Starlight.Mapping;

/// <summary>
/// Clears the tiles in a rectangle for the mapping editor's Delete tool. The engine's rectangle eraser removes the
/// entities in it; this removes the floor.
/// </summary>
public sealed partial class MappingTileEraseSystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _xform = default!;

    private List<Entity<MapGridComponent>> _grids = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<MappingEraseTilesEvent>(OnEraseTiles);
    }

    private void OnEraseTiles(MappingEraseTilesEvent ev, EntitySessionEventArgs args)
    {
        if (!_admin.HasAdminFlag(args.SenderSession, AdminFlags.Mapping) ||
            ev.Size.X > MappingEraseTilesEvent.MaxSize ||
            ev.Size.Y > MappingEraseTilesEvent.MaxSize)
        {
            return;
        }

        var centre = _xform.ToMapCoordinates(GetCoordinates(ev.Centre));
        if (centre.MapId == MapId.Nullspace)
            return;

        var area = new Box2Rotated(Box2.CenteredAround(centre.Position, ev.Size), ev.Rotation, centre.Position);
        EraseTiles(centre.MapId, area);
    }

    /// <summary>
    /// Turns every tile whose centre is inside <paramref name="area"/> (world space) into space, on every grid.
    /// </summary>
    public void EraseTiles(MapId mapId, Box2Rotated area)
    {
        _grids.Clear();
        _maps.FindGridsIntersecting(mapId, area.CalcBoundingBox(), ref _grids);

        var tiles = new List<(Vector2i, Tile)>();
        foreach (var grid in _grids)
        {
            tiles.Clear();
            var enumerator = _maps.GetTilesIntersecting(grid, grid.Comp, area);
            while (enumerator.MoveNext(out var tileRef))
            {
                if (area.Contains(_maps.GridTileToWorldPos(grid, grid.Comp, tileRef.GridIndices)))
                    tiles.Add((tileRef.GridIndices, Tile.Empty));
            }

            if (tiles.Count > 0)
                _maps.SetTiles(grid, grid.Comp, tiles);
        }
    }
}
