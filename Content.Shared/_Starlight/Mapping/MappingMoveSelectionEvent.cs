using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Mapping;

/// <summary>
/// Sent by the mapping editor's Select and Copy tools: moves or copies everything in a rectangle of tiles on one grid
/// (tiles, the entities parented to the grid there, and decals), turning it in quarter turns and shifting it by whole
/// tiles. See <see cref="MappingSelectionTransform"/>.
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

    /// <summary>The tile the selection turns around. Inside the selection.</summary>
    public Vector2i Pivot;

    /// <summary>How many clockwise quarter turns to turn the selection.</summary>
    public int Turns;

    /// <summary>Copy the selection there instead of moving it, leaving the original where it is.</summary>
    public bool Copy;

    public MappingMoveSelectionEvent(NetEntity grid, Vector2i min, Vector2i max, Vector2i offset, Vector2i pivot, int turns,
        bool copy = false)
    {
        Grid = grid;
        Min = min;
        Max = max;
        Offset = offset;
        Pivot = pivot;
        Turns = turns;
        Copy = copy;
    }
}
