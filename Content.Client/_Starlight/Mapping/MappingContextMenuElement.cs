using Content.Client.ContextMenu.UI;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Starlight.Mapping;

/// <summary>
/// A context menu entry with a plain texture for its icon, for things that aren't entities: tiles, decals, and what
/// can be done with them.
/// </summary>
public sealed class MappingContextMenuElement : ContextMenuElement
{
    public MappingContextMenuElement(string text, Texture? icon, Color? modulate = null) : base(text)
    {
        if (icon == null)
            return;

        // Drawn over the (empty) entity sprite view that every entry has.
        Icon.AddChild(new TextureRect
        {
            Texture = icon,
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            ModulateSelfOverride = modulate,
            HorizontalExpand = true,
            VerticalExpand = true,
        });
    }
}
