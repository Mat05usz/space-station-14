using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Mapping;

/// <summary>
/// Sent by the mapping editor's Mark tool: cuts a tile out of every mark over it. A mark with nothing left is removed.
/// </summary>
[Serializable, NetSerializable]
public sealed class MappingCutMarksEvent : EntityEventArgs
{
    public NetEntity Grid;

    public Vector2i Tile;

    public MappingCutMarksEvent(NetEntity grid, Vector2i tile)
    {
        Grid = grid;
        Tile = tile;
    }
}
