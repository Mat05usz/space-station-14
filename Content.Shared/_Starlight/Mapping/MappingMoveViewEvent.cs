using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Mapping;

/// <summary>
/// Sent by the mapping editor when a middle-mouse drag of the view ends: moves the mapper's entity to the new view
/// centre, so what loads around it (entities, decals) follows the view.
/// </summary>
[Serializable, NetSerializable]
public sealed class MappingMoveViewEvent : EntityEventArgs
{
    /// <summary>Where the mapper's entity should go. Must be on the map it's already on.</summary>
    public MapCoordinates Target;

    public MappingMoveViewEvent(MapCoordinates target)
    {
        Target = target;
    }
}
