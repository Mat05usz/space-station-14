using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Mapping;

/// <summary>
/// Notes a mapper has left on a grid in the mapping editor, such as "boring" over a part they want to redo. They're
/// part of the grid rather than entities, tiles or decals, so no other tool can pick them up, move or delete them,
/// and only the mapping editor draws them. They're saved with the map, so autosaves keep them; a test stops them
/// reaching a shipped map.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class MappingMarksComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<MappingMark> Marks = new();
}

/// <summary>A note over a rectangle of a grid's tiles, less any tiles cut out of it.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class MappingMark
{
    /// <summary>The lower-left tile the mark covers.</summary>
    [DataField(required: true)]
    public Vector2i Min;

    /// <summary>The upper-right tile the mark covers, inclusive.</summary>
    [DataField(required: true)]
    public Vector2i Max;

    [DataField]
    public MappingMarkKind Kind = MappingMarkKind.Boring;

    /// <summary>Tiles in the rectangle that have been cut out of the mark.</summary>
    [DataField]
    public HashSet<Vector2i> Holes = new();

    public MappingMark()
    {
    }

    public MappingMark(Vector2i min, Vector2i max, MappingMarkKind kind)
    {
        Min = Vector2i.ComponentMin(min, max);
        Max = Vector2i.ComponentMax(min, max);
        Kind = kind;
    }

    /// <summary>How many tiles the rectangle has, holes included.</summary>
    public int Area => (Max.X - Min.X + 1) * (Max.Y - Min.Y + 1);

    /// <summary>Whether the mark covers the tile: it's in the rectangle and hasn't been cut out.</summary>
    public bool Contains(Vector2i tile) =>
        tile.X >= Min.X && tile.X <= Max.X && tile.Y >= Min.Y && tile.Y <= Max.Y && !Holes.Contains(tile);
}

/// <summary>What a mark says. Each kind has its own text in the editor (<c>mapping-mark-*</c>).</summary>
[Serializable, NetSerializable]
public enum MappingMarkKind : byte
{
    Boring,
}
