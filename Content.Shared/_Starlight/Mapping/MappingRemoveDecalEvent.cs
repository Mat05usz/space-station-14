using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Mapping;

/// <summary>
/// Sent by the mapping editor's right-click menu to remove one decal of a grid. Unlike the decal eraser, which removes
/// every decal near the cursor, this removes only the one chosen.
/// </summary>
[Serializable, NetSerializable]
public sealed class MappingRemoveDecalEvent : EntityEventArgs
{
    public NetEntity Grid;

    public uint Decal;

    public MappingRemoveDecalEvent(NetEntity grid, uint decal)
    {
        Grid = grid;
        Decal = decal;
    }
}
