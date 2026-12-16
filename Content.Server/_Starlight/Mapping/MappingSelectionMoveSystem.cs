using System.Numerics;
using Content.Server.Administration.Managers;
using Content.Server.Decals;
using Content.Shared._Starlight.Mapping;
using Content.Shared.Administration;
using Content.Shared.Decals;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Timing;

namespace Content.Server._Starlight.Mapping;

/// <summary>
/// Moves or copies a rectangle of a grid for the mapping editor's Select and Copy tools: its tiles, the entities
/// parented to the grid inside it, and its decals.
/// </summary>
public sealed partial class MappingSelectionMoveSystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private IDependencyCollection _dependencies = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private MapLoaderSystem _mapLoader = default!;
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

        if (ev.Copy)
            CopySelection((gridUid.Value, grid), min, max, ev.Offset, ev.Pivot, turns);
        else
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

        // Gather everything before changing anything: moving one thing mustn't change what else is selected.
        var (tiles, entities, decals) = Gather(grid, min, max);
        if (TryComp(grid, out DecalGridComponent? decalGrid))
        {
            foreach (var (id, _) in decals)
                _decals.RemoveDecal(grid, id, decalGrid);
        }

        // Lay the destination tiles first, so moved entities have floor to anchor to and nothing under an
        // entity that's still waiting to move turns to space.
        var destinations = LayTiles(grid, tiles, pivot, turns, offset);

        foreach (var uid in entities)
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

        foreach (var (_, decal) in decals)
            PlaceDecal(grid, decal, pivot, turns, offset);
    }

    /// <summary>
    /// Copies everything from tile <paramref name="min"/> to tile <paramref name="max"/> (inclusive), placed as
    /// <see cref="MoveSelection"/> would move it, and leaves the original where it is. Entities are copied whole, with
    /// their data and contents, as a map save would keep them.
    /// </summary>
    public void CopySelection(Entity<MapGridComponent> grid, Vector2i min, Vector2i max, Vector2i offset,
        Vector2i pivot = default, int turns = 0)
    {
        var (tiles, entities, decals) = Gather(grid, min, max);

        // Tiles first, so the copies have floor to anchor to.
        LayTiles(grid, tiles, pivot, turns, offset);
        CopyEntities(grid, entities, pivot, turns, offset);

        foreach (var (_, decal) in decals)
            PlaceDecal(grid, decal, pivot, turns, offset);
    }

    /// <summary>
    /// What's selected: the tiles that aren't space, the entities parented to the grid (except those of players), and
    /// the decals whose centre is inside.
    /// </summary>
    private (List<(Vector2i Indices, Tile Tile)> Tiles, List<EntityUid> Entities, List<(uint Id, Decal Decal)> Decals)
        Gather(Entity<MapGridComponent> grid, Vector2i min, Vector2i max)
    {
        var tileSize = grid.Comp.TileSize;
        var bounds = new Box2((Vector2) min * tileSize, (Vector2) (max + Vector2i.One) * tileSize);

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

        var entities = new List<EntityUid>();
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!HasComp<ActorComponent>(child) && bounds.Contains(Transform(child).LocalPosition))
                entities.Add(child);
        }

        var decals = new List<(uint, Decal)>();
        if (TryComp(grid, out DecalGridComponent? decalGrid))
        {
            foreach (var chunk in decalGrid.ChunkCollection.ChunkCollection.Values)
            {
                foreach (var (id, decal) in chunk.Decals)
                {
                    // A decal's coordinates are its bottom-left corner, so test its centre.
                    if (bounds.Contains(decal.Coordinates + new Vector2(0.5f)))
                        decals.Add((id, decal));
                }
            }
        }

        return (tiles, entities, decals);
    }

    /// <summary>Lays the selection's tiles at their destination. Returns where they went.</summary>
    private HashSet<Vector2i> LayTiles(Entity<MapGridComponent> grid, List<(Vector2i Indices, Tile Tile)> tiles,
        Vector2i pivot, int turns, Vector2i offset)
    {
        var destinations = new HashSet<Vector2i>();
        var newTiles = new List<(Vector2i, Tile)>(tiles.Count);
        foreach (var (indices, tile) in tiles)
        {
            var destination = MappingSelectionTransform.Tile(indices, pivot, turns, offset);
            destinations.Add(destination);
            newTiles.Add((destination, RotateTile(tile, turns)));
        }

        _maps.SetTiles(grid, grid.Comp, newTiles);
        return destinations;
    }

    /// <summary>Adds <paramref name="decal"/> at its destination.</summary>
    private void PlaceDecal(Entity<MapGridComponent> grid, Decal decal, Vector2i pivot, int turns, Vector2i offset)
    {
        // Turn the decal around its centre, then put its corner back.
        var centre = MappingSelectionTransform.Point(decal.Coordinates + new Vector2(0.5f), pivot, turns, offset,
            grid.Comp.TileSize);
        var position = centre - new Vector2(0.5f);
        var placed = decal.WithCoordinates(position)
            .WithRotation(decal.Angle + MappingSelectionTransform.TurnAngle(turns));
        _decals.TryAddDecal(placed, new EntityCoordinates(grid, position), out _);
    }

    /// <summary>
    /// Copies entities whole by saving them, as a map save would, and loading the save back. The save gives each
    /// original an id that its copy keeps, so each copy is placed the way <see cref="MoveSelection"/> would move its
    /// original, and anchored if the original is. References to entities outside the copy are dropped.
    /// </summary>
    private void CopyEntities(Entity<MapGridComponent> grid, List<EntityUid> entities, Vector2i pivot, int turns,
        Vector2i offset)
    {
        var serializer = new EntitySerializer(_dependencies, SerializationOptions.Default with
        {
            MissingEntityBehaviour = MissingEntityBehaviour.Ignore,
            ErrorOnOrphan = false,
            LogAutoInclude = null,
        });

        var roots = new HashSet<EntityUid>();
        foreach (var uid in entities)
        {
            // Entities that maps don't save can't be copied this way.
            if (!TerminatingOrDeleted(uid) && serializer.IsSerializable(uid))
                roots.Add(uid);
        }

        if (roots.Count == 0)
            return;

        MappingDataNode data;
        try
        {
            serializer.SerializeEntityRecursive(roots);
            data = serializer.Write();
        }
        catch (Exception e)
        {
            Log.Error($"Couldn't copy the selection's entities: {e}");
            return;
        }

        // The copies start in null-space, unanchored, and are put in place below.
        var loadOptions = new MapLoadOptions
        {
            DeserializationOptions = DeserializationOptions.Default with
            {
                StoreYamlUids = true,
                // References to entities outside the copy were dropped on purpose.
                LogInvalidEntities = false,
            },
        };

        if (!_mapLoader.TryLoadGeneric(data, "mapping editor copy", out var result, loadOptions))
        {
            Log.Error("Couldn't load the copied entities.");
            return;
        }

        var copies = new Dictionary<int, EntityUid>();
        foreach (var uid in result.Entities)
        {
            if (!TryComp(uid, out YamlUidComponent? yamlUid))
                continue;

            copies[yamlUid.Uid] = uid;
            // Only needed to match copies to originals here; a later save gives them ids of their own.
            RemComp(uid, yamlUid);
        }

        var tileSize = grid.Comp.TileSize;
        var turnAngle = MappingSelectionTransform.TurnAngle(turns);
        var placed = new HashSet<EntityUid>();
        foreach (var original in roots)
        {
            if (!serializer.YamlUidMap.TryGetValue(original, out var yamlId) ||
                !copies.TryGetValue(yamlId, out var copy) ||
                TerminatingOrDeleted(copy))
            {
                continue;
            }

            var source = Transform(original);
            var position = MappingSelectionTransform.Point(source.LocalPosition, pivot, turns, offset, tileSize);
            var coordinates = new EntityCoordinates(grid, position);
            var xform = Transform(copy);
            _xform.SetCoordinates(copy, xform, coordinates, source.LocalRotation + turnAngle);
            placed.Add(copy);

            if (source.Anchored)
                _xform.AnchorEntity((copy, xform), grid, _maps.TileIndicesFor(grid, grid.Comp, coordinates));
        }

        // Anything that didn't get placed would be left in null-space.
        foreach (var orphan in result.Orphans)
        {
            if (!placed.Contains(orphan))
                QueueDel(orphan);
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
