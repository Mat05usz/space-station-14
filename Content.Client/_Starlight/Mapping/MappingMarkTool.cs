using Content.Shared._Starlight.Mapping;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._Starlight.Mapping;

/// <summary>
/// The mapping editor's Mark tool: drag out a rectangle to mark it (<see cref="MappingMarksComponent"/>),
/// right-click to cut a tile out of a mark, middle-click to remove a mark whole. The server does the work.
/// </summary>
public sealed partial class MappingMarkTool
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IEntityNetworkManager _network = default!;

    private readonly SharedMapSystem _maps;
    private readonly MappingGridDrag _drag = new();

    public MappingMarkTool()
    {
        IoCManager.InjectDependencies(this);
        _maps = _entities.System<SharedMapSystem>();
    }

    /// <summary>Whether the left button is held and a rectangle follows the cursor.</summary>
    public bool Dragging { get; private set; }

    /// <inheritdoc cref="MappingGridDrag.Grid"/>
    public EntityUid Grid => _drag.Grid;

    /// <inheritdoc cref="MappingGridDrag.Min"/>
    public Vector2i Min => _drag.Min;

    /// <inheritdoc cref="MappingGridDrag.Max"/>
    public Vector2i Max => _drag.Max;

    /// <inheritdoc cref="MappingGridDrag.SpaceArea"/>
    public (MapId Map, Box2 Area)? SpaceDrag => Dragging ? _drag.SpaceArea : null;

    public bool TooLarge
    {
        get
        {
            var size = Max - Min + Vector2i.One;
            return size.X > MappingAddMarkEvent.MaxSize || size.Y > MappingAddMarkEvent.MaxSize;
        }
    }

    public void MouseDown(MapCoordinates mouse)
    {
        Dragging = _drag.Begin(mouse);
    }

    public void MouseUp(MapCoordinates mouse)
    {
        if (!Dragging)
            return;

        Update(mouse);
        if (Dragging && _entities.HasComponent<MapGridComponent>(Grid) && !TooLarge)
        {
            _network.SendSystemNetworkMessage(
                new MappingAddMarkEvent(_entities.GetNetEntity(Grid), Min, Max, MappingMarkKind.Boring));
        }

        Reset();
    }

    /// <summary>Follows the cursor while dragging.</summary>
    public void Update(MapCoordinates mouse)
    {
        if (Dragging && !_drag.Update(mouse))
            Reset();
    }

    /// <summary>Removes, whole, the marks under the cursor. Returns false if there were none.</summary>
    public bool RemoveAt(MapCoordinates mouse) =>
        SendForMarksAt(mouse, (grid, tile) => new MappingRemoveMarksEvent(grid, tile));

    /// <summary>Cuts the tile under the cursor out of the marks over it. Returns false if there were none.</summary>
    public bool CutAt(MapCoordinates mouse) =>
        SendForMarksAt(mouse, (grid, tile) => new MappingCutMarksEvent(grid, tile));

    /// <summary>
    /// Sends the server an event for each grid with a mark under the cursor. Returns false if there were none.
    /// </summary>
    private bool SendForMarksAt(MapCoordinates mouse, Func<NetEntity, Vector2i, EntityEventArgs> makeEvent)
    {
        if (mouse.MapId == MapId.Nullspace)
            return false;

        var found = false;
        var query = _entities.AllEntityQueryEnumerator<MappingMarksComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var marks, out var grid, out var xform))
        {
            if (xform.MapID != mouse.MapId)
                continue;

            // Marks can cover empty tiles, so this goes by the grid's tiles rather than what's under the cursor.
            var tile = _maps.WorldToTile(uid, grid, mouse.Position);
            if (!marks.Marks.Exists(mark => mark.Contains(tile)))
                continue;

            _network.SendSystemNetworkMessage(makeEvent(_entities.GetNetEntity(uid), tile));
            found = true;
        }

        return found;
    }

    /// <summary>Stops a drag without marking anything. Returns false if there was no drag.</summary>
    public bool Cancel()
    {
        if (!Dragging)
            return false;

        Reset();
        return true;
    }

    public void Reset()
    {
        Dragging = false;
        _drag.Reset();
    }
}
