using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Mapping;

/// <summary>
/// Sent by the mapping editor's Delete tool when it erases a rectangle (Ctrl+drag): turns every tile whose centre is
/// inside the rectangle into space. The engine's rectangle eraser only removes entities, so this goes with it.
/// The rectangle is described the way the engine's eraser describes it.
/// </summary>
[Serializable, NetSerializable]
public sealed class MappingEraseTilesEvent : EntityEventArgs
{
    /// <summary>The largest rectangle, in tiles per side, the server will clear.</summary>
    public const float MaxSize = 256f;

    /// <summary>The rectangle's centre.</summary>
    public NetCoordinates Centre;

    /// <summary>The rectangle's width and height, in world units.</summary>
    public Vector2 Size;

    /// <summary>The rectangle's rotation around its centre.</summary>
    public Angle Rotation;

    public MappingEraseTilesEvent(NetCoordinates centre, Vector2 size, Angle rotation)
    {
        Centre = centre;
        Size = size;
        Rotation = rotation;
    }
}
