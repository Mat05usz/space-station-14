using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Mapping;

/// <summary>
/// Sent by the mapping editor's Select tool: moves everything in a rectangle of tiles on one grid (tiles, the
/// entities parented to the grid there, and decals) by a whole number of tiles.
/// </summary>
[Serializable, NetSerializable]
public sealed class MappingMoveSelectionEvent : EntityEventArgs
{
    /// <summary>The largest selection, in tiles per side, the server will move.</summary>
    public const int MaxSize = 256;

    public NetEntity Grid;

    /// <summary>One corner of the selection, in the grid's tile indices.</summary>
    public Vector2i Min;

    /// <summary>The opposite corner, inclusive.</summary>
    public Vector2i Max;

    /// <summary>How far to move the selection, in tiles.</summary>
    public Vector2i Offset;

    public MappingMoveSelectionEvent(NetEntity grid, Vector2i min, Vector2i max, Vector2i offset)
    {
        Grid = grid;
        Min = min;
        Max = max;
        Offset = offset;
    }
}
