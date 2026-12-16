using System.Numerics;
using Content.Shared._Starlight.Mapping;
using Content.Shared.Decals;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._Starlight.Mapping;

/// <summary>
/// The mapping editor's Select and Copy tools. Drag out a rectangle on a grid; on release, its contents follow the
/// cursor (in whole tiles) until the next left click moves them there. In <see cref="Copy"/> mode, each left click
/// places a copy instead and keeps hold of the selection, so it can be placed again. The server does the work; this
/// only keeps the selection and a snapshot of its contents for the preview.
/// </summary>
public sealed partial class MappingSelectionTool
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IEntityNetworkManager _network = default!;
    [Dependency] private IPlayerManager _player = default!;

    private readonly SharedMapSystem _maps;
    private readonly MappingGridDrag _drag = new();

    private Vector2i _grab;

    public MappingSelectionTool()
    {
        IoCManager.InjectDependencies(this);
        _maps = _entities.System<SharedMapSystem>();
    }

    public enum SelectionPhase
    {
        /// <summary>Waiting for a drag to start.</summary>
        Idle,
        /// <summary>The left button is held and the rectangle follows the cursor.</summary>
        Dragging,
        /// <summary>The selection is picked up and follows the cursor.</summary>
        Moving,
    }

    public SelectionPhase Phase { get; private set; }

    /// <summary>Whether placing the selection copies it rather than moving it.</summary>
    public bool Copy { get; set; }

    /// <summary>The grid the selection is on. Invalid while a drag that started over space hasn't covered a grid.</summary>
    public EntityUid Grid => _drag.Grid;

    /// <summary>
    /// While dragging from space without having covered a grid yet, the dragged area in world coordinates, so it can
    /// still be drawn.
    /// </summary>
    public (MapId Map, Box2 Area)? SpaceDrag => Phase == SelectionPhase.Dragging ? _drag.SpaceArea : null;

    /// <summary>The selection's lower-left tile.</summary>
    public Vector2i Min => _drag.Min;

    /// <summary>The selection's upper-right tile, inclusive.</summary>
    public Vector2i Max => _drag.Max;

    /// <summary>While moving, how many tiles the selection has been moved from where it was picked up.</summary>
    public Vector2i Offset { get; private set; }

    /// <summary>The tile the selection was picked up by. It stays under the cursor, and the selection turns around it.</summary>
    public Vector2i Pivot => _grab;

    /// <summary>While moving, how many clockwise quarter turns the selection has been turned (0 to 3).</summary>
    public int Turns { get; private set; }

    public bool TooLarge
    {
        get
        {
            var size = Max - Min + Vector2i.One;
            return size.X > MappingMoveSelectionEvent.MaxSize || size.Y > MappingMoveSelectionEvent.MaxSize;
        }
    }

    // Snapshot of the selection when it was picked up, for the preview.
    public readonly List<(Vector2i Indices, Tile Tile)> Tiles = new();
    public readonly List<EntityUid> Entities = new();
    public readonly List<Decal> Decals = new();

    public void MouseDown(MapCoordinates mouse)
    {
        switch (Phase)
        {
            case SelectionPhase.Idle:
                // Over space, the grid is picked once the drag covers one. Empty tiles are never moved anyway.
                if (_drag.Begin(mouse))
                    Phase = SelectionPhase.Dragging;
                break;
            case SelectionPhase.Moving:
                Update(mouse);
                if ((Offset != Vector2i.Zero || Turns != 0) && !TooLarge && _entities.EntityExists(Grid))
                {
                    _network.SendSystemNetworkMessage(
                        new MappingMoveSelectionEvent(_entities.GetNetEntity(Grid), Min, Max, Offset, Pivot, Turns, Copy));
                }

                // A copy can be placed again; a move is done.
                if (!Copy)
                    Reset();
                break;
        }
    }

    public void MouseUp(MapCoordinates mouse)
    {
        if (Phase != SelectionPhase.Dragging)
            return;

        Update(mouse);
        if (!_entities.HasComponent<MapGridComponent>(Grid))
        {
            // Dragged over nothing but space.
            Reset();
            return;
        }

        Collect();
        _grab = _drag.End;
        Offset = Vector2i.Zero;
        Turns = 0;
        Phase = SelectionPhase.Moving;
    }

    /// <summary>Turns the selection a quarter turn clockwise. Returns false if nothing is picked up.</summary>
    public bool Rotate()
    {
        if (Phase != SelectionPhase.Moving)
            return false;

        Turns = MappingSelectionTransform.Normalize(Turns + 1);
        return true;
    }

    /// <summary>Follows the cursor: resizes the rectangle while dragging, moves the selection while moving.</summary>
    public void Update(MapCoordinates mouse)
    {
        switch (Phase)
        {
            case SelectionPhase.Idle:
                return;
            case SelectionPhase.Dragging:
                if (!_drag.Update(mouse))
                    Reset();
                return;
        }

        if (!_entities.TryGetComponent(Grid, out MapGridComponent? grid) ||
            !_entities.TryGetComponent(Grid, out TransformComponent? xform))
        {
            Reset();
            return;
        }

        if (mouse.MapId == xform.MapID)
            Offset = _maps.WorldToTile(Grid, grid, mouse.Position) - _grab;
    }

    /// <summary>Drops the selection without moving anything. Returns false if there was nothing to drop.</summary>
    public bool Cancel()
    {
        if (Phase == SelectionPhase.Idle)
            return false;

        Reset();
        return true;
    }

    public void Reset()
    {
        Phase = SelectionPhase.Idle;
        _drag.Reset();
        Offset = Vector2i.Zero;
        Turns = 0;
        Tiles.Clear();
        Entities.Clear();
        Decals.Clear();
    }

    // Same rules as the server's MappingSelectionMoveSystem, so the preview shows what will move.
    private void Collect()
    {
        Tiles.Clear();
        Entities.Clear();
        Decals.Clear();

        if (!_entities.TryGetComponent(Grid, out MapGridComponent? grid) || TooLarge)
            return;

        var min = Min;
        var max = Max;
        var bounds = new Box2((Vector2) min * grid.TileSize, (Vector2) (max + Vector2i.One) * grid.TileSize);

        for (var x = min.X; x <= max.X; x++)
        {
            for (var y = min.Y; y <= max.Y; y++)
            {
                var indices = new Vector2i(x, y);
                if (_maps.TryGetTileRef(Grid, grid, indices, out var tileRef) && !tileRef.Tile.IsEmpty)
                    Tiles.Add((indices, tileRef.Tile));
            }
        }

        var children = _entities.GetComponent<TransformComponent>(Grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (child != _player.LocalEntity &&
                bounds.Contains(_entities.GetComponent<TransformComponent>(child).LocalPosition))
            {
                Entities.Add(child);
            }
        }

        // Draw floors under walls, as the game does.
        Entities.Sort((a, b) => DrawDepth(a).CompareTo(DrawDepth(b)));

        if (_entities.TryGetComponent(Grid, out DecalGridComponent? decalGrid))
        {
            foreach (var chunk in decalGrid.ChunkCollection.ChunkCollection.Values)
            {
                foreach (var decal in chunk.Decals.Values)
                {
                    if (bounds.Contains(decal.Coordinates + new Vector2(0.5f)))
                        Decals.Add(decal);
                }
            }

            Decals.Sort((a, b) => a.ZIndex.CompareTo(b.ZIndex));
        }
    }

    private int DrawDepth(EntityUid uid) =>
        _entities.TryGetComponent(uid, out SpriteComponent? sprite) ? sprite.DrawDepth : int.MinValue;
}
