using System.Numerics;
using Content.Server.Administration.Managers;
using Content.Server.Decals;
using Content.Shared._Starlight.Mapping;
using Content.Shared.Administration;
using Content.Shared.Decals;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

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
    [Dependency] private ITileDefinitionManager _tileDefinitions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _xform = default!;

    /// <summary>Tiles a move left behind, cleared once their tick comes. See <see cref="MoveSelection"/>.</summary>
    private readonly List<(EntityUid Grid, GameTick Tick, List<(Vector2i, Tile)> Tiles)> _pendingVacate = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<MappingMoveSelectionEvent>(OnMoveSelection);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        for (var i = 0; i < _pendingVacate.Count; i++)
        {
            var (gridUid, tick, tiles) = _pendingVacate[i];
            if (tick > _timing.CurTick)
                continue;

            _pendingVacate.RemoveAt(i--);
            if (TryComp(gridUid, out MapGridComponent? grid) && !TerminatingOrDeleted(gridUid))
                _maps.SetTiles(gridUid, grid, tiles);
        }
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
        var turns = MappingSelectionTransform.Normalize(ev.Turns);
        if ((ev.Offset == Vector2i.Zero && turns == 0) ||
            size.X > MappingMoveSelectionEvent.MaxSize ||
            size.Y > MappingMoveSelectionEvent.MaxSize ||
            ev.Pivot.X < min.X || ev.Pivot.Y < min.Y || ev.Pivot.X > max.X || ev.Pivot.Y > max.Y)
        {
            return;
        }

        MoveSelection((gridUid.Value, grid), min, max, ev.Offset, ev.Pivot, turns);
    }

    /// <summary>
    /// Moves everything from tile <paramref name="min"/> to tile <paramref name="max"/> (inclusive): turned
    /// <paramref name="turns"/> clockwise quarter turns around tile <paramref name="pivot"/>, then moved by
    /// <paramref name="offset"/> tiles. What was already at the destination stays, with its tiles overwritten where
    /// the selection has tiles. Players' entities are left where they are.
    /// </summary>
    public void MoveSelection(Entity<MapGridComponent> grid, Vector2i min, Vector2i max, Vector2i offset,
        Vector2i pivot = default, int turns = 0)
    {
        var tileSize = grid.Comp.TileSize;
        var turnAngle = MappingSelectionTransform.TurnAngle(turns);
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
            var destination = MappingSelectionTransform.Tile(indices, pivot, turns, offset);
            destinations.Add(destination);
            newTiles.Add((destination, RotateTile(tile, turns)));
        }

        _maps.SetTiles(grid, grid.Comp, newTiles);

        foreach (var (uid, _) in entities)
        {
            if (TerminatingOrDeleted(uid))
                continue;

            var xform = Transform(uid);
            var position = MappingSelectionTransform.Point(xform.LocalPosition, pivot, turns, offset, tileSize);
            var coordinates = new EntityCoordinates(grid, position);
            var rotation = xform.LocalRotation + turnAngle;

            if (!xform.Anchored)
            {
                _xform.SetCoordinates(uid, xform, coordinates, rotation);
                continue;
            }

            MoveAnchored((uid, xform), grid, coordinates, rotation);
        }

        // Then clear the tiles the selection left behind, but on a later tick. A client applies a tick's tile changes
        // before its entity moves, and a tile turning to space unanchors whatever is on it. In the same tick, that
        // would be everything the client hasn't moved yet: it ends up unanchored client-side, so it's drawn wrong or
        // not at all and still collides.
        var vacated = new List<(Vector2i, Tile)>();
        foreach (var (indices, _) in tiles)
        {
            if (!destinations.Contains(indices))
                vacated.Add((indices, Tile.Empty));
        }

        if (vacated.Count > 0)
            _pendingVacate.Add((grid, _timing.CurTick + 1, vacated));

        foreach (var decal in decals)
        {
            // Turn the decal around its centre, then put its corner back.
            var centre = MappingSelectionTransform.Point(decal.Coordinates + new Vector2(0.5f), pivot, turns, offset, tileSize);
            var position = centre - new Vector2(0.5f);
            var moved = decal.WithCoordinates(position).WithRotation(decal.Angle + turnAngle);
            _decals.TryAddDecal(moved, new EntityCoordinates(grid, position), out _);
        }
    }

    /// <summary>
    /// Moves an anchored entity to another tile of the same grid without unanchoring it. Moving it the usual way
    /// unanchors it first, and some entities don't survive that: a cable takes it as being cut, drops a coil and
    /// deletes itself. So this moves its grid cell directly, as the engine does when it re-anchors, and raises
    /// <see cref="ReAnchorEvent"/> so cables and pipes reconnect.
    /// </summary>
    private void MoveAnchored(Entity<TransformComponent> entity, Entity<MapGridComponent> grid,
        EntityCoordinates coordinates, Angle rotation)
    {
        var (uid, xform) = entity;
        var from = _maps.TileIndicesFor(grid, grid.Comp, xform.Coordinates);
        var to = _maps.TileIndicesFor(grid, grid.Comp, coordinates);

        _maps.RemoveFromSnapGridCell(grid, grid.Comp, from, uid);
        if (!_maps.AddToSnapGridCell(grid, grid.Comp, to, uid))
        {
            // No floor there to anchor to; leave it where it was.
            _maps.AddToSnapGridCell(grid, grid.Comp, from, uid);
            return;
        }

        var snapped = new EntityCoordinates(grid, _maps.GridTileToLocal(grid, grid.Comp, to).Position);
        _xform.SetCoordinates(uid, xform, snapped, rotation, unanchor: false);

        // Send the anchored state along with the move, as the engine's re-anchor does, so a client that unanchored
        // it for any reason anchors it again.
        DirtyField(uid, xform, nameof(TransformComponent.Anchored));

        var ev = new ReAnchorEvent(uid, grid, grid, to, xform);
        RaiseLocalEvent(uid, ref ev);
    }

    /// <summary>Turns a tile's texture with the selection, for tiles that can be turned.</summary>
    private Tile RotateTile(Tile tile, int turns)
    {
        if (turns == 0 || !_tileDefinitions.TryGetDefinition(tile.TypeId, out var definition) ||
            !definition.AllowRotationMirror)
        {
            return tile;
        }

        return new Tile(tile.TypeId, tile.Flags, tile.Variant,
            MappingSelectionTransform.RotateTile(tile.RotationMirroring, turns));
    }
}
