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

    /// <summary>Turns the Copy tool (the Select tool, but leaving the original where it is) on or off.</summary>
    public static readonly BoundKeyFunction MappingToggleCopy = "MappingToggleCopy";

    /// <summary>Turns the Mark tool on or off.</summary>
    public static readonly BoundKeyFunction MappingToggleMark = "MappingToggleMark";

    /// <summary>
    /// Drags out a selection, then places it, while the Select or Copy tool is on; drags out a mark while the Mark
    /// tool is on.
    /// </summary>
    public static readonly BoundKeyFunction MappingSelect = "MappingSelect";

    /// <summary>Drags the view around while held.</summary>
    public static readonly BoundKeyFunction MappingPanCamera = "MappingPanCamera";
}
