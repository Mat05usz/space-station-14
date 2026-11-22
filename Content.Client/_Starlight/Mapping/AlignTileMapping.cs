using System.Numerics;
using Robust.Client.Placement;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._Starlight.Mapping;

/// <summary>
/// Tile placement for the mapping editor. Works like <c>AlignTileAny</c> (snaps onto a grid up to a tile away),
/// except that a tile placed away from every grid is snapped to whole-tile world coordinates. The server builds
/// a new grid around that tile, so grids started this way line up with each other instead of sitting wherever
/// the cursor happened to be.
/// </summary>
public sealed class AlignTileMapping : PlacementMode
{
    // Same reach as AlignTileAny: a tile up to about one tile off a grid's edge joins that grid.
    private const float SearchBoxSize = 2f;

    public override bool HasLineMode => true;
    public override bool HasGridMode => true;

    public AlignTileMapping(PlacementManager pMan) : base(pMan) { }

    public override void AlignPlacementMode(ScreenCoordinates mouseScreen)
    {
        var entities = pManager.EntityManager;
        var xform = entities.System<SharedTransformSystem>();
        var maps = entities.System<SharedMapSystem>();

        MouseCoords = ScreenToCursorGrid(mouseScreen).AlignWithClosestGridTile(SearchBoxSize, entities);

        if (xform.GetGrid(MouseCoords) is { } gridUid && entities.TryGetComponent(gridUid, out MapGridComponent? grid))
        {
            CurrentTile = maps.GetTileRef(gridUid, grid, MouseCoords);
            GridDistancing = grid.TileSize;
            MouseCoords = maps.GridTileToLocal(gridUid, grid, CurrentTile.GridIndices);
            return;
        }

        // No grid nearby. The server puts the new grid's corner half a tile below and left of the point it
        // gets, so sending a tile centre puts the grid on whole-tile coordinates.
        var mapCoords = xform.ToMapCoordinates(MouseCoords);
        var tileCentre = new Vector2(MathF.Floor(mapCoords.Position.X) + 0.5f, MathF.Floor(mapCoords.Position.Y) + 0.5f);
        MouseCoords = xform.ToCoordinates(new MapCoordinates(tileCentre, mapCoords.MapId));
        GridDistancing = 1f;
    }

    public override bool IsValidPosition(EntityCoordinates position) => RangeCheck(position);
}
