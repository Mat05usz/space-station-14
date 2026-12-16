using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Mapping;

/// <summary>
/// Sent by the mapping editor's right-click menu to turn one tile of a grid into space.
/// </summary>
[Serializable, NetSerializable]
public sealed class MappingRemoveTileEvent : EntityEventArgs
{
    public NetEntity Grid;

    public Vector2i Indices;

    public MappingRemoveTileEvent(NetEntity grid, Vector2i indices)
    {
        Grid = grid;
        Indices = indices;
    }
}
