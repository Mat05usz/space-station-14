using System.Numerics;
using Content.Server.Administration.Managers;
using Content.Server.Decals;
using Content.Shared._Starlight.Mapping;
using Content.Shared.Administration;
using Content.Shared.Decals;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server._Starlight.Mapping;

/// <summary>
/// Moves a rectangle of a grid for the mapping editor's Select tool: its tiles, the entities parented to the grid
/// inside it, and its decals.
/// </summary>
public sealed partial class MappingSelectionMoveSystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _xform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<MappingMoveSelectionEvent>(OnMoveSelection);
    }

    private void OnMoveSelection(MappingMoveSelectionEvent ev, EntitySessionEventArgs args)
    {
        if (!_admin.HasAdminFlag(args.SenderSession, AdminFlags.Mapping) ||
            !TryGetEntity(ev.Grid, out var gridUid) ||
            !TryComp(gridUid, out MapGridComponent? grid))
        {
            return;
        }

        var min = Vector2i.ComponentMin(ev.Min, ev.Max);
        var max = Vector2i.ComponentMax(ev.Min, ev.Max);
        var size = max - min + Vector2i.One;
        if (ev.Offset == Vector2i.Zero ||
            size.X > MappingMoveSelectionEvent.MaxSize ||
            size.Y > MappingMoveSelectionEvent.MaxSize)
        {
            return;
        }

        MoveSelection((gridUid.Value, grid), min, max, ev.Offset);
    }

    /// <summary>
    /// Moves everything from tile <paramref name="min"/> to tile <paramref name="max"/> (inclusive) by
    /// <paramref name="offset"/> tiles. What was already at the destination stays, with its tiles overwritten where
    /// the selection has tiles. Players' entities are left where they are.
    /// </summary>
    public void MoveSelection(Entity<MapGridComponent> grid, Vector2i min, Vector2i max, Vector2i offset)
    {
        var tileSize = grid.Comp.TileSize;
        var shift = (Vector2) offset * tileSize;
        var bounds = new Box2((Vector2) min * tileSize, (Vector2) (max + Vector2i.One) * tileSize);

        // Gather everything before changing anything: moving one thing mustn't change what else is selected.
        var tiles = new List<(Vector2i Indices, Tile Tile)>();
        for (var x = min.X; x <= max.X; x++)
        {
            for (var y = min.Y; y <= max.Y; y++)
            {
                var indices = new Vector2i(x, y);
                if (_maps.TryGetTileRef(grid, grid.Comp, indices, out var tileRef) && !tileRef.Tile.IsEmpty)
                    tiles.Add((indices, tileRef.Tile));
            }
        }

        var entities = new List<(EntityUid Uid, bool Anchored)>();
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            var childXform = Transform(child);
            if (!HasComp<ActorComponent>(child) && bounds.Contains(childXform.LocalPosition))
                entities.Add((child, childXform.Anchored));
        }

        var decals = new List<Decal>();
        if (TryComp(grid, out DecalGridComponent? decalGrid))
        {
            var decalIds = new List<uint>();
            foreach (var chunk in decalGrid.ChunkCollection.ChunkCollection.Values)
            {
                foreach (var (id, decal) in chunk.Decals)
                {
                    // A decal's coordinates are its bottom-left corner, so test its centre.
                    if (!bounds.Contains(decal.Coordinates + new Vector2(0.5f)))
                        continue;

                    decalIds.Add(id);
                    decals.Add(decal);
                }
            }

            foreach (var id in decalIds)
                _decals.RemoveDecal(grid, id, decalGrid);
        }

        // Lay the destination tiles first, so moved entities have floor to anchor to and nothing under an
        // entity that's still waiting to move turns to space.
        var destinations = new HashSet<Vector2i>();
        var newTiles = new List<(Vector2i, Tile)>(tiles.Count);
        foreach (var (indices, tile) in tiles)
        {
            destinations.Add(indices + offset);
            newTiles.Add((indices + offset, tile));
        }

        _maps.SetTiles(grid, grid.Comp, newTiles);

        foreach (var (uid, anchored) in entities)
        {
            if (TerminatingOrDeleted(uid))
                continue;

            var xform = Transform(uid);
            var coordinates = new EntityCoordinates(grid, xform.LocalPosition + shift);
            _xform.SetCoordinates(uid, xform, coordinates);

            if (anchored)
                _xform.AnchorEntity((uid, xform), grid, _maps.TileIndicesFor(grid, grid.Comp, coordinates));
        }

        // Then clear the tiles the selection left behind.
        var vacated = new List<(Vector2i, Tile)>();
        foreach (var (indices, _) in tiles)
        {
            if (!destinations.Contains(indices))
                vacated.Add((indices, Tile.Empty));
        }

        _maps.SetTiles(grid, grid.Comp, vacated);

        foreach (var decal in decals)
        {
            var position = decal.Coordinates + shift;
            _decals.TryAddDecal(decal.WithCoordinates(position), new EntityCoordinates(grid, position), out _);
        }
    }
}
