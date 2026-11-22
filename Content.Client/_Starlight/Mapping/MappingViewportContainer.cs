using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Starlight.Mapping;

/// <summary>
/// Holds the mapping editor's game viewport and reports scroll-wheel input that no child control
/// handled, so the editor can zoom the camera with it.
/// </summary>
public sealed class MappingViewportContainer : LayoutContainer
{
    public event Action<GUIMouseWheelEventArgs>? UnhandledMouseWheel;

    public MappingViewportContainer()
    {
        // Wheel events bubble up from the hovered control but skip controls that ignore the mouse.
        MouseFilter = MouseFilterMode.Pass;
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);

        if (!args.Handled)
            UnhandledMouseWheel?.Invoke(args);
    }
}
