using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Mapping;

/// <summary>Sent by the mapping editor's Mark tool: puts a mark over a rectangle of a grid's tiles.</summary>
[Serializable, NetSerializable]
public sealed class MappingAddMarkEvent : EntityEventArgs
{
    /// <summary>The largest mark, in tiles per side, the server will put down.</summary>
    public const int MaxSize = 256;

    public NetEntity Grid;

    /// <summary>One corner tile of the mark.</summary>
    public Vector2i From;

    /// <summary>The opposite corner tile, inclusive.</summary>
    public Vector2i To;

    public MappingMarkKind Kind;

    public MappingAddMarkEvent(NetEntity grid, Vector2i from, Vector2i to, MappingMarkKind kind)
    {
        Grid = grid;
        From = from;
        To = to;
        Kind = kind;
    }
}
