using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._Starlight.Mapping;

/// <summary>
/// A rectangle of a grid's tiles dragged out with the mouse, for the mapping editor's Select, Copy and Mark tools.
/// A drag that starts over space has no grid yet: it takes whichever grid it covers most, and its first corner is
/// the point it started at, in that grid's tiles.
/// </summary>
public sealed partial class MappingGridDrag
{
    [Dependency] private IEntityManager _entities = default!;

    private readonly SharedMapSystem _maps;
    private readonly SharedTransformSystem _xform;

    private Vector2i _start;
    private Vector2i _end;

    private bool _startedInSpace;
    private MapCoordinates _dragStart;
    private Vector2 _dragEnd;
    private List<Entity<MapGridComponent>> _candidates = new();

    public MappingGridDrag()
    {
        IoCManager.InjectDependencies(this);
        _maps = _entities.System<SharedMapSystem>();
        _xform = _entities.System<SharedTransformSystem>();
    }

    /// <summary>The grid the rectangle is on. Invalid while a drag that started over space hasn't covered a grid.</summary>
    public EntityUid Grid { get; private set; }

    /// <summary>The tile the cursor was last over, in <see cref="Grid"/>'s tiles.</summary>
    public Vector2i End => _end;

    /// <summary>The rectangle's lower-left tile.</summary>
    public Vector2i Min => Vector2i.ComponentMin(_start, _end);

    /// <summary>The rectangle's upper-right tile, inclusive.</summary>
    public Vector2i Max => Vector2i.ComponentMax(_start, _end);

    /// <summary>
    /// While a drag that started over space hasn't covered a grid, the dragged area in world coordinates, so it can
    /// still be drawn.
    /// </summary>
    public (MapId Map, Box2 Area)? SpaceArea =>
        _startedInSpace && !Grid.IsValid()
            ? (_dragStart.MapId, Box2.FromTwoPoints(_dragStart.Position, _dragEnd))
            : null;

    /// <summary>Starts a drag at the cursor. Returns false if the cursor isn't on a map.</summary>
    public bool Begin(MapCoordinates mouse)
    {
        if (mouse.MapId == MapId.Nullspace)
            return false;

        if (_maps.TryFindGridAt(mouse, out var grid, out var gridComp))
        {
            _startedInSpace = false;
            Grid = grid;
            _start = _end = _maps.WorldToTile(grid, gridComp, mouse.Position);
            return true;
        }

        // Over space: the grid is picked once the drag covers one.
        _startedInSpace = true;
        _dragStart = mouse;
        _dragEnd = mouse.Position;
        Grid = EntityUid.Invalid;
        return true;
    }

    /// <summary>
    /// Moves the rectangle's far corner to the cursor. Returns false if its grid has gone, and the drag should stop.
    /// </summary>
    public bool Update(MapCoordinates mouse)
    {
        if (_startedInSpace)
        {
            if (mouse.MapId != _dragStart.MapId)
                return true;

            _dragEnd = mouse.Position;
            PickGrid();
            if (!Grid.IsValid())
                return true;
        }

        if (!_entities.TryGetComponent(Grid, out MapGridComponent? grid) ||
            !_entities.TryGetComponent(Grid, out TransformComponent? xform))
        {
            return false;
        }

        if (mouse.MapId == xform.MapID)
            _end = _maps.WorldToTile(Grid, grid, mouse.Position);

        return true;
    }

    public void Reset()
    {
        Grid = EntityUid.Invalid;
        _startedInSpace = false;
    }

    /// <summary>
    /// For a drag that started over space: picks the grid the dragged area overlaps most, and puts the rectangle's
    /// first corner at the drag's start in that grid's tiles.
    /// </summary>
    private void PickGrid()
    {
        var area = Box2.FromTwoPoints(_dragStart.Position, _dragEnd);
        _candidates.Clear();
        _maps.FindGridsIntersecting(_dragStart.MapId, area, ref _candidates);

        Entity<MapGridComponent>? best = null;
        var bestOverlap = -1f;
        foreach (var candidate in _candidates)
        {
            var gridArea = _xform.GetWorldMatrix(candidate).TransformBox(candidate.Comp.LocalAABB);
            var overlap = gridArea.Intersects(area) ? Box2.Area(gridArea.Intersect(area)) : 0f;
            if (overlap <= bestOverlap)
                continue;

            best = candidate;
            bestOverlap = overlap;
        }

        if (best is not { } picked)
        {
            Grid = EntityUid.Invalid;
            return;
        }

        Grid = picked;
        _start = _maps.WorldToTile(picked, picked.Comp, _dragStart.Position);
    }
}
