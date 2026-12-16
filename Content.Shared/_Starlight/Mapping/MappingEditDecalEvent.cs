using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Mapping;

/// <summary>
/// Sent by the mapping editor's decal edit window: sets a decal's colour, rotation, draw depth and whether it's
/// cleanable. The decal keeps its id and place.
/// </summary>
[Serializable, NetSerializable]
public sealed class MappingEditDecalEvent : EntityEventArgs
{
    public NetEntity Grid;

    public uint Decal;

    /// <summary>The decal's colour, or null to draw it as its sprite is.</summary>
    public Color? Color;

    public Angle Angle;

    public int ZIndex;

    public bool Cleanable;

    public MappingEditDecalEvent(NetEntity grid, uint decal, Color? color, Angle angle, int zIndex, bool cleanable)
    {
        Grid = grid;
        Decal = decal;
        Color = color;
        Angle = angle;
        ZIndex = zIndex;
        Cleanable = cleanable;
    }
}
