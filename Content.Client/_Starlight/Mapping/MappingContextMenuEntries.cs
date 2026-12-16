using System.Linq;
using System.Numerics;
using Content.Client._Starlight.Mapping.UI;
using Content.Client.ContextMenu.UI;
using Content.Client.Resources;
using Content.Shared._Starlight.Mapping;
using Content.Shared.Decals;
using Content.Shared.Maps;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._Starlight.Mapping;

/// <summary>
/// The mapping editor's right-click menu lists the entities under the cursor; this adds the tile and the decals there.
/// Each has a sub-menu to pick it (as the Pick tool would), edit it in a window, or delete it.
/// </summary>
public sealed class MappingContextMenuEntries
{
    private const string PickIcon = "/Textures/Interface/eyedropper.svg.png";
    private const string EditIcon = "/Textures/Interface/VerbIcons/settings.svg.192dpi.png";
    private const string DeleteIcon = "/Textures/Interface/eraser.svg.png";

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IEntityNetworkManager _network = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private ITileDefinitionManager _tileDefinitions = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private readonly SharedMapSystem _maps;
    private readonly SpriteSystem _sprite;
    private readonly SharedTransformSystem _xform;
    private readonly ContextMenuUIController _context;

    private readonly Action<ContentTileDefinition> _pickTile;
    private readonly Action<Decal> _pickDecal;

    /// <summary>The open edit window, if any. Editing something else replaces it.</summary>
    private DefaultWindow? _editWindow;

    public MappingContextMenuEntries(Action<ContentTileDefinition> pickTile, Action<Decal> pickDecal)
    {
        IoCManager.InjectDependencies(this);
        _maps = _entities.System<SharedMapSystem>();
        _sprite = _entities.System<SpriteSystem>();
        _xform = _entities.System<SharedTransformSystem>();
        _context = _ui.GetUIController<ContextMenuUIController>();
        _pickTile = pickTile;
        _pickDecal = pickDecal;
    }

    /// <summary>
    /// Menu entries for the tile at <paramref name="coordinates"/> and the decals over it, tile first.
    /// </summary>
    public List<ContextMenuElement> Build(MapCoordinates coordinates)
    {
        var elements = new List<ContextMenuElement>();
        if (!_maps.TryFindGridAt(coordinates, out var gridUid, out var grid))
            return elements;

        var netGrid = _entities.GetNetEntity(gridUid);

        var indices = _maps.TileIndicesFor(gridUid, grid, coordinates);
        if (_maps.TryGetTileRef(gridUid, grid, indices, out var tileRef) && !tileRef.Tile.IsEmpty &&
            _tileDefinitions[tileRef.Tile.TypeId] is ContentTileDefinition tile)
        {
            var name = Loc.GetString("mapping-context-tile", ("name", Loc.GetString(tile.Name)));
            elements.Add(Entry(name, TileIcon(tile, tileRef.Tile.Variant), null,
                () => _pickTile(tile),
                () => EditTile(Loc.GetString(tile.Name), tile, tileRef.Tile, netGrid, indices),
                () => _network.SendSystemNetworkMessage(new MappingRemoveTileEvent(netGrid, indices))));
        }

        var local = Vector2.Transform(coordinates.Position, _xform.GetInvWorldMatrix(gridUid));
        var decals = _entities.TryGetComponent(gridUid, out DecalGridComponent? decalGrid)
            ? DecalsAt(decalGrid, local)
            : new List<(uint Id, Decal Decal)>();

        foreach (var (id, decal) in decals)
        {
            var prototype = _prototypes.TryIndex<DecalPrototype>(decal.Id, out var proto) ? proto : null;
            var name = Loc.GetString("mapping-context-decal", ("name", decal.Id));
            var icon = prototype == null ? null : _sprite.Frame0(prototype.Sprite);
            elements.Add(Entry(name, icon, decal.Color,
                () => _pickDecal(decal),
                () => EditDecal(decal.Id, decal, netGrid, id),
                () => _network.SendSystemNetworkMessage(new MappingRemoveDecalEvent(netGrid, id))));
        }

        return elements;
    }

    private void EditTile(string name, ContentTileDefinition definition, Tile tile, NetEntity grid, Vector2i indices)
    {
        var window = new MappingTileEditWindow(name, definition, tile);
        window.OnChanged += (variant, rotationMirroring) =>
            _network.SendSystemNetworkMessage(new MappingEditTileEvent(grid, indices, variant, rotationMirroring));
        OpenEditWindow(window);
    }

    private void EditDecal(string name, Decal decal, NetEntity grid, uint id)
    {
        var window = new MappingDecalEditWindow(name, decal);
        window.OnChanged += (color, angle, zIndex, cleanable) =>
            _network.SendSystemNetworkMessage(new MappingEditDecalEvent(grid, id, color, angle, zIndex, cleanable));
        OpenEditWindow(window);
    }

    private void OpenEditWindow(DefaultWindow window)
    {
        _editWindow?.Close();
        _editWindow = window;
        window.OnClose += () =>
        {
            if (_editWindow == window)
                _editWindow = null;
        };
        window.OpenCenteredRight();
    }

    /// <summary>Closes the edit window, if one is open.</summary>
    public void CloseEditWindow()
    {
        _editWindow?.Close();
    }

    /// <summary>The decals of a grid that cover <paramref name="local"/> (grid-local), topmost first.</summary>
    public static List<(uint Id, Decal Decal)> DecalsAt(DecalGridComponent decalGrid, Vector2 local)
    {
        var found = new List<(uint Id, Decal Decal)>();

        // A decal covers the tile-sized square above and to the right of its coordinates, so one covering this point
        // can belong to a neighbouring chunk.
        var chunks = new HashSet<Vector2i>
        {
            SharedDecalSystem.GetChunkIndices(local),
            SharedDecalSystem.GetChunkIndices(local - new Vector2(1, 0)),
            SharedDecalSystem.GetChunkIndices(local - new Vector2(0, 1)),
            SharedDecalSystem.GetChunkIndices(local - new Vector2(1, 1)),
        };

        foreach (var chunkIndices in chunks)
        {
            if (!decalGrid.ChunkCollection.ChunkCollection.TryGetValue(chunkIndices, out var chunk))
                continue;

            foreach (var (id, decal) in chunk.Decals)
            {
                var corner = decal.Coordinates;
                if (local.X >= corner.X && local.X <= corner.X + 1 && local.Y >= corner.Y && local.Y <= corner.Y + 1)
                    found.Add((id, decal));
            }
        }

        return found.OrderByDescending(d => d.Decal.ZIndex).ThenByDescending(d => d.Id).ToList();
    }

    private ContextMenuElement Entry(string name, Texture? icon, Color? modulate, Action pick, Action edit, Action delete)
    {
        var element = new MappingContextMenuElement(name, icon, modulate);
        var subMenu = new ContextMenuPopup(_context, element);
        _context.AddElement(subMenu, Action(Loc.GetString("mapping-context-pick"), PickIcon, pick));
        _context.AddElement(subMenu, Action(Loc.GetString("mapping-context-edit"), EditIcon, edit));
        _context.AddElement(subMenu, Action(Loc.GetString("mapping-context-delete"), DeleteIcon, delete));

        // Clicking the entry itself opens its sub-menu, as hovering does.
        element.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.Use)
                return;

            args.Handle();
            _context.OpenSubMenu(element);
        };

        return element;
    }

    private ContextMenuElement Action(string text, string iconPath, Action action)
    {
        var element = new MappingContextMenuElement(text, _resources.GetTexture(iconPath));
        element.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.Use)
                return;

            args.Handle();
            _context.Close();
            action();
        };

        return element;
    }

    /// <summary>One variant of a tile's texture, which is a strip of square variants.</summary>
    private Texture? TileIcon(ContentTileDefinition tile, byte variant)
    {
        if (tile.Sprite is not { } path || !_resources.TryGetResource<TextureResource>(path, out var resource))
            return null;

        var texture = resource.Texture;
        var size = texture.Height;
        var index = variant < texture.Width / size ? variant : 0;
        return new AtlasTexture(texture, UIBox2.FromDimensions(index * size, 0, size, size));
    }
}
