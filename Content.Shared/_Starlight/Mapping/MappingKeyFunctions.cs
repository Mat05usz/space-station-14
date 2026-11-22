using Robust.Shared.Input;

namespace Content.Shared._Starlight.Mapping;

/// <summary>
/// Key functions for the mapping editor's Starlight tools. Bound in <c>keybinds.yml</c>.
/// </summary>
[KeyFunctions]
public static class MappingKeyFunctions
{
    /// <summary>Turns the Select tool on or off.</summary>
    public static readonly BoundKeyFunction MappingToggleSelect = "MappingToggleSelect";

    /// <summary>Drags out a selection, then places it, while the Select tool is on.</summary>
    public static readonly BoundKeyFunction MappingSelect = "MappingSelect";

    /// <summary>Drags the view around while held.</summary>
    public static readonly BoundKeyFunction MappingPanCamera = "MappingPanCamera";
}
