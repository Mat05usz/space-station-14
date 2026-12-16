using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Mapping;

/// <summary>Sent by the mapping editor's Mark tool: removes, whole, every mark over a tile of a grid.</summary>
[Serializable, NetSerializable]
public sealed class MappingRemoveMarksEvent : EntityEventArgs
{
    public NetEntity Grid;

    public Vector2i Tile;

    public MappingRemoveMarksEvent(NetEntity grid, Vector2i tile)
    {
        Grid = grid;
        Tile = tile;
    }
}
