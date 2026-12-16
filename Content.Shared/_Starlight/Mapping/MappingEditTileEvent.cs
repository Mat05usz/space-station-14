using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Mapping;

/// <summary>
/// Sent by the mapping editor's tile edit window: sets which variant of its texture a tile shows, and how it's turned
/// and mirrored. The tile keeps its type.
/// </summary>
[Serializable, NetSerializable]
public sealed class MappingEditTileEvent : EntityEventArgs
{
    public NetEntity Grid;

    public Vector2i Indices;

    public byte Variant;

    /// <inheritdoc cref="Robust.Shared.Map.Tile.RotationMirroring"/>
    public byte RotationMirroring;

    public MappingEditTileEvent(NetEntity grid, Vector2i indices, byte variant, byte rotationMirroring)
    {
        Grid = grid;
        Indices = indices;
        Variant = variant;
        RotationMirroring = rotationMirroring;
    }
}
