using Robust.Shared.Map;

namespace Content.Client._Starlight.Mapping;

/// <summary>
/// Client-only: while on the local mapper's entity, the view is centred on <see cref="Target"/> instead of the entity.
/// Added by <see cref="MappingCameraPanSystem"/> for a middle-mouse drag, and removed once the server has moved the
/// entity there.
/// </summary>
[RegisterComponent]
public sealed partial class MappingCameraPanComponent : Component
{
    /// <summary>Where the view is centred.</summary>
    [ViewVariables]
    public MapCoordinates Target;

    /// <summary>When the drag ended, or null while it's still going.</summary>
    [ViewVariables]
    public TimeSpan? ReleasedAt;
}
