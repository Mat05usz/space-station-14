using System.Numerics;
using Content.Server.Decals;
using Content.Shared.Decals;
using Robust.Server.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Starlight.Mapping;

/// <summary>
/// Joins grids that touch edge to edge into one grid. Filling the gap between two grids with tiles leaves them as
/// two grids side by side, so mappers run the <c>mergetouching</c> command to join them.
/// </summary>
public sealed partial class MappingGridMergeSystem : EntitySystem
{
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private GridFixtureSystem _gridFixture = default!;
    [Dependency] private MappingMarksSystem _marks = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _xform = default!;

    private static readonly Vector2i[] CardinalOffsets = [Vector2i.Right, Vector2i.Left, Vector2i.Up, Vector2i.Down];

    private readonly List<Decal> _decalBuffer = [];

    /// <summary>
    /// Merges into one grid every grid that touches <paramref name="grid"/>, directly or through grids merged
    /// before it, and is lined up with it (same rotation, whole-tile offset). Each merge keeps the grid with more
    /// tiles, along with its components. Grids that touch but aren't lined up are left alone.
    /// </summary>
    /// <returns>The grid left at the end, and how many grids were merged into it.</returns>
    public (EntityUid Grid, int Merged) MergeTouching(EntityUid grid)
    {
        var merged = 0;
        while (FindTouchingAligned(grid) is { } other)
        {
            var (keep, absorb) = TileCount(grid) >= TileCount(other) ? (grid, other) : (other, grid);
            if (!TryGetOffset(keep, absorb, out var offset))
                break; // FindTouchingAligned already checked this; stop rather than loop forever.

            Merge(keep, absorb, offset);
            grid = keep;
            merged++;
        }

        return (grid, merged);
    }

    private EntityUid? FindTouchingAligned(EntityUid grid)
    {
        var comp = Comp<MapGridComponent>(grid);
        var mapId = Transform(grid).MapID;
        var rejected = new HashSet<EntityUid>();

        foreach (var tile in _maps.GetAllTiles(grid, comp))
        {
            foreach (var dir in CardinalOffsets)
            {
                var neighbour = tile.GridIndices + dir;
                if (_maps.TryGetTileRef(grid, comp, neighbour, out var own) && !own.Tile.IsEmpty)
                    continue;

                var world = _maps.GridTileToWorldPos(grid, comp, neighbour);
                if (!_maps.TryFindGridAt(mapId, world, out var other, out _) || other == grid || rejected.Contains(other))
                    continue;

                if (TryGetOffset(grid, other, out _))
                    return other;

                rejected.Add(other);
            }
        }

        return null;
    }

    /// <summary>
    /// The origin of <paramref name="other"/> in <paramref name="grid"/>'s tile coordinates, if the two grids line up.
    /// </summary>
    private bool TryGetOffset(EntityUid grid, EntityUid other, out Vector2i offset)
    {
        offset = default;
        var gridXform = Transform(grid);
        var otherXform = Transform(other);

        if (Comp<MapGridComponent>(grid).TileSize != Comp<MapGridComponent>(other).TileSize ||
            !_xform.GetWorldRotation(gridXform).EqualsApprox(_xform.GetWorldRotation(otherXform)))
        {
            return false;
        }

        var local = Vector2.Transform(_xform.GetWorldPosition(otherXform), _xform.GetInvWorldMatrix(gridXform));
        offset = new Vector2i((int) MathF.Round(local.X), (int) MathF.Round(local.Y));
        return (local - offset).Length() < 0.01f;
    }

    private void Merge(EntityUid keep, EntityUid absorb, Vector2i offset)
    {
        // The engine's merge moves tiles and entities but not decals or the editor's marks, which are deleted with the
        // absorbed grid.
        _marks.CopyMarks(absorb, keep, offset);
        _decalBuffer.Clear();
        if (TryComp(absorb, out DecalGridComponent? decalGrid))
        {
            foreach (var chunk in decalGrid.ChunkCollection.ChunkCollection.Values)
                _decalBuffer.AddRange(chunk.Decals.Values);
        }

        _gridFixture.Merge(keep, absorb, offset, Angle.Zero);

        foreach (var decal in _decalBuffer)
        {
            var position = decal.Coordinates + offset;
            _decals.TryAddDecal(decal.WithCoordinates(position), new EntityCoordinates(keep, position), out _);
        }
    }

    private int TileCount(EntityUid grid)
    {
        var count = 0;
        foreach (var _ in _maps.GetAllTiles(grid, Comp<MapGridComponent>(grid)))
            count++;

        return count;
    }
}
