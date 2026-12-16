using System.Linq;
using System.Numerics;
using Content.Client._Starlight.Mapping; // Starlight
using Content.Client.Administration.Managers;
using Content.Client.ContextMenu.UI;
using Content.Client.Decals;
using Content.Client.Gameplay;
using Content.Client.Movement.Systems; // Starlight
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Gameplay;
using Content.Client.Verbs;
using Content.Shared._Starlight.Mapping; // Starlight
using Content.Shared.Administration;
using Content.Shared.Decals;
using Content.Shared.Input;
using Content.Shared.Maps;
using Content.Shared.Movement.Components; // Starlight
using Content.Shared.Movement.Systems; // Starlight
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Placement;
using Robust.Client.Player; // Starlight
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Enums;
using Robust.Shared.Input; // Starlight
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using static System.StringComparison;
using static Robust.Client.UserInterface.Controls.BaseButton;
using static Robust.Client.UserInterface.Controls.LineEdit;
using static Robust.Client.UserInterface.Controls.OptionButton;
using static Robust.Shared.Input.Binding.PointerInputCmdHandler;

namespace Content.Client.Mapping;

public sealed partial class MappingState : GameplayStateBase
{
    #if !FULL_RELEASE
    [Dependency] private IClientAdminManager _admin = default!;
    #endif

    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IEntityNetworkManager _entityNetwork = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private ILogManager _log = default!;
    [Dependency] private MappingManager _mapping = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlacementManager _placement = default!;
    [Dependency] private IPlayerManager _player = default!; // Starlight
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IGameTiming _timing = default!;

    private EntityMenuUIController _entityMenuController = default!;

    // Starlight begin: scroll-wheel zoom
    /// <summary>Zoom factor applied per scroll-wheel notch.</summary>
    private const float ScrollZoomStep = 1.2f;

    /// <summary>
    /// Furthest the scroll wheel zooms out: seven of the zoom-out keybind's 1.5 steps, about 17 times the normal view,
    /// enough to see a whole station. The server sees as far, so all of it is sent.
    /// </summary>
    private static readonly Vector2 ScrollMaxZoom = SharedContentEyeSystem.DefaultZoom * MathF.Pow(SharedContentEyeSystem.ZoomMod, 7);

    private ContentEyeSystem _contentEye = default!;
    // Starlight end

    // Starlight begin: Favourites category
    private MappingFavourites _favouriteList = default!;
    private MappingPrototype _favourites = default!;
    // Starlight end

    private MappingCameraPanSystem _pan = default!; // Starlight: middle-mouse drag of the view
    private bool _eraserRemovesTiles; // Starlight: whether the active eraser is the Delete tool's
    private MappingSelectionTool _selection = default!; // Starlight: the Select tool
    // Starlight begin: the Mark tool, and whether marks are shown
    private MappingMarkTool _markTool = default!;
    private bool _showMarks = true;
    // Starlight end
    private MappingContextMenuEntries _contextEntries = default!; // Starlight: tiles and decals in the right-click menu

    private DecalPlacementSystem _decal = default!;
    private SharedMapSystem _map = default!;
    private SpriteSystem _sprite = default!;
    private TransformSystem _transform = default!;
    private VerbSystem _verbs = default!;

    private readonly ISawmill _sawmill;
    private readonly GameplayStateLoadController _loadController;
    private bool _setup;
    private readonly List<MappingPrototype> _allPrototypes = new();
    private readonly Dictionary<IPrototype, MappingPrototype> _allPrototypesDict = new();
    private readonly Dictionary<Type, Dictionary<string, MappingPrototype>> _idDict = new();
    private readonly List<MappingPrototype> _prototypes = new();
    private (TimeSpan At, MappingSpawnButton Button)? _lastClicked;
    private Control? _scrollTo;
    private bool _updatePlacement;
    private bool _updateEraseDecal;

    private MappingScreen Screen => (MappingScreen) UserInterfaceManager.ActiveScreen!;
    private MainViewport Viewport => UserInterfaceManager.ActiveScreen!.GetWidget<MainViewport>()!;

    public CursorState State { get; set; }

    public MappingState()
    {
        IoCManager.InjectDependencies(this);

        _sawmill = _log.GetSawmill("mapping");
        _loadController = UserInterfaceManager.GetUIController<GameplayStateLoadController>();
    }

    protected override void Startup()
    {
        EnsureSetup();
        base.Startup();

        UserInterfaceManager.LoadScreen<MappingScreen>();
        _loadController.LoadScreen();

        var context = _input.Contexts.GetContext("common");
        context.AddFunction(ContentKeyFunctions.MappingUnselect);
        context.AddFunction(ContentKeyFunctions.SaveMap);
        context.AddFunction(ContentKeyFunctions.MappingEnablePick);
        context.AddFunction(ContentKeyFunctions.MappingEnableDelete);
        context.AddFunction(ContentKeyFunctions.MappingPick);
        context.AddFunction(ContentKeyFunctions.MappingRemoveDecal);
        context.AddFunction(ContentKeyFunctions.MappingCancelEraseDecal);
        context.AddFunction(ContentKeyFunctions.MappingOpenContextMenu);
        context.AddFunction(MappingKeyFunctions.MappingToggleSelect); // Starlight
        context.AddFunction(MappingKeyFunctions.MappingToggleCopy); // Starlight
        context.AddFunction(MappingKeyFunctions.MappingToggleMark); // Starlight
        context.AddFunction(MappingKeyFunctions.MappingSelect); // Starlight
        context.AddFunction(MappingKeyFunctions.MappingPanCamera); // Starlight

        Screen.DecalSystem = _decal;
        Screen.Prototypes.SearchBar.OnTextChanged += OnSearch;
        Screen.Prototypes.CollapseAllButton.OnPressed += OnCollapseAll;
        Screen.Prototypes.ClearSearchButton.OnPressed += OnClearSearch;
        Screen.Prototypes.GetPrototypeData += OnGetData;
        Screen.Prototypes.SelectionChanged += OnSelected;
        Screen.Prototypes.CollapseToggled += OnCollapseToggled;
        Screen.Pick.OnPressed += OnPickPressed;
        Screen.Delete.OnPressed += OnDeletePressed;
        Screen.Select.OnPressed += OnSelectPressed; // Starlight
        Screen.Copy.OnPressed += OnCopyPressed; // Starlight
        Screen.Mark.OnPressed += OnMarkPressed; // Starlight
        Screen.ShowMarks.OnToggled += OnShowMarksToggled; // Starlight
        Screen.ShowMarks.Pressed = _showMarks; // Starlight
        Screen.EntityReplaceButton.OnToggled += OnEntityReplacePressed;
        Screen.EntityPlacementMode.OnItemSelected += OnEntityPlacementSelected;
        Screen.EraseEntityButton.OnToggled += OnEraseEntityPressed;
        Screen.EraseDecalButton.OnToggled += OnEraseDecalPressed;
        Screen.ViewportContainer.UnhandledMouseWheel += OnViewportMouseWheel; // Starlight
        Screen.Prototypes.RightClicked += OnPrototypeRightClicked; // Starlight
        _placement.PlacementChanged += OnPlacementChanged;

        CommandBinds.Builder
            .Bind(ContentKeyFunctions.MappingUnselect, new PointerInputCmdHandler(HandleMappingUnselect, outsidePrediction: true))
            .Bind(ContentKeyFunctions.SaveMap, new PointerInputCmdHandler(HandleSaveMap, outsidePrediction: true))
            .Bind(ContentKeyFunctions.MappingEnablePick, new PointerStateInputCmdHandler(HandleEnablePick, HandleDisablePick, outsidePrediction: true))
            .Bind(ContentKeyFunctions.MappingEnableDelete, new PointerStateInputCmdHandler(HandleEnableDelete, HandleDisableDelete, outsidePrediction: true))
            .Bind(ContentKeyFunctions.MappingPick, new PointerInputCmdHandler(HandlePick, outsidePrediction: true))
            .Bind(ContentKeyFunctions.MappingRemoveDecal, new PointerInputCmdHandler(HandleEditorCancelPlace, outsidePrediction: true))
            .Bind(ContentKeyFunctions.MappingCancelEraseDecal, new PointerInputCmdHandler(HandleCancelEraseDecal, outsidePrediction: true))
            .Bind(ContentKeyFunctions.MappingOpenContextMenu, new PointerInputCmdHandler(HandleOpenContextMenu, outsidePrediction: true))
            // Starlight begin: the Select tool
            .Bind(MappingKeyFunctions.MappingToggleSelect, new PointerInputCmdHandler(HandleToggleSelect, outsidePrediction: true))
            .Bind(MappingKeyFunctions.MappingToggleCopy, new PointerInputCmdHandler(HandleToggleCopy, outsidePrediction: true))
            .Bind(MappingKeyFunctions.MappingToggleMark, new PointerInputCmdHandler(HandleToggleMark, outsidePrediction: true))
            .Bind(MappingKeyFunctions.MappingSelect, new PointerStateInputCmdHandler(HandleSelectDown, HandleSelectUp, outsidePrediction: true))
            // Starlight end
            // Starlight: runs just before the placement manager finishes a Ctrl+drag erase, to clear the tiles too
            .BindBefore(EngineKeyFunctions.EditorPlaceObject, new PointerInputCmdHandler(HandleEraseRectTiles, outsidePrediction: true), typeof(PlacementManager))
            // Starlight: middle-mouse drag moves the view
            .Bind(MappingKeyFunctions.MappingPanCamera, new PointerStateInputCmdHandler(HandlePanDown, HandlePanUp, outsidePrediction: true))
            .Register<MappingState>();

        _overlays.AddOverlay(new MappingOverlay(this));
        // Starlight begin: the Select tool
        _selection = new MappingSelectionTool();
        _overlays.AddOverlay(new MappingSelectionOverlay(_selection, () => IsSelecting));
        _markTool = new MappingMarkTool();
        _overlays.AddOverlay(new MappingMarksOverlay(_markTool, () => _showMarks, () => State == CursorState.Mark));
        // Starlight end

        _prototypeManager.PrototypesReloaded += OnPrototypesReloaded;

        Screen.Prototypes.UpdateVisible(_prototypes);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs obj)
    {
        if (!obj.WasModified<EntityPrototype>() &&
            !obj.WasModified<ContentTileDefinition>() &&
            !obj.WasModified<DecalPrototype>())
        {
            return;
        }

        ReloadPrototypes();

        // Starlight begin: show the rebuilt list; the old buttons point at the old entries
        Deselect();
        Screen.Prototypes.UpdateVisible(_prototypes);
        OnSearch(new LineEditEventArgs(Screen.Prototypes.SearchBar, Screen.Prototypes.SearchBar.Text));
        // Starlight end
    }

    private bool HandleOpenContextMenu(in PointerInputCmdArgs args)
    {
        // Starlight: right-click drops a selection the Select or Copy tool is holding
        if (IsSelecting && _selection.Cancel())
            return true;

        // Starlight: with the Mark tool, right-click stops a drag or cuts a tile out of the marks under the cursor
        if (HandleMarkRightClick(args.Coordinates))
            return true;

        Deselect();

        var coords = _transform.ToMapCoordinates(args.Coordinates);
        // Starlight begin: the menu also lists the tile and decals under the cursor
        _verbs.TryGetEntityMenuEntities(coords, out var entities);
        var extra = _contextEntries.Build(coords);
        if (entities != null || extra.Count > 0)
            _entityMenuController.OpenRootMenu(entities ?? new List<EntityUid>(), extraElements: extra);
        // Starlight end

        return true;
    }

    protected override void Shutdown()
    {
        CommandBinds.Unregister<MappingState>();

        Screen.Prototypes.SearchBar.OnTextChanged -= OnSearch;
        Screen.Prototypes.CollapseAllButton.OnPressed -= OnCollapseAll;
        Screen.Prototypes.ClearSearchButton.OnPressed -= OnClearSearch;
        Screen.Prototypes.GetPrototypeData -= OnGetData;
        Screen.Prototypes.SelectionChanged -= OnSelected;
        Screen.Prototypes.CollapseToggled -= OnCollapseToggled;
        Screen.Pick.OnPressed -= OnPickPressed;
        Screen.Delete.OnPressed -= OnDeletePressed;
        Screen.Select.OnPressed -= OnSelectPressed; // Starlight
        Screen.Copy.OnPressed -= OnCopyPressed; // Starlight
        Screen.Mark.OnPressed -= OnMarkPressed; // Starlight
        Screen.ShowMarks.OnToggled -= OnShowMarksToggled; // Starlight
        Screen.EntityReplaceButton.OnToggled -= OnEntityReplacePressed;
        Screen.EntityPlacementMode.OnItemSelected -= OnEntityPlacementSelected;
        Screen.EraseEntityButton.OnToggled -= OnEraseEntityPressed;
        Screen.EraseDecalButton.OnToggled -= OnEraseDecalPressed;
        Screen.ViewportContainer.UnhandledMouseWheel -= OnViewportMouseWheel; // Starlight
        Screen.Prototypes.RightClicked -= OnPrototypeRightClicked; // Starlight
        _placement.PlacementChanged -= OnPlacementChanged;
        _prototypeManager.PrototypesReloaded -= OnPrototypesReloaded;

        UserInterfaceManager.ClearWindows();
        _loadController.UnloadScreen();
        UserInterfaceManager.UnloadScreen();

        var context = _input.Contexts.GetContext("common");
        context.RemoveFunction(ContentKeyFunctions.MappingUnselect);
        context.RemoveFunction(ContentKeyFunctions.SaveMap);
        context.RemoveFunction(ContentKeyFunctions.MappingEnablePick);
        context.RemoveFunction(ContentKeyFunctions.MappingEnableDelete);
        context.RemoveFunction(ContentKeyFunctions.MappingPick);
        context.RemoveFunction(ContentKeyFunctions.MappingRemoveDecal);
        context.RemoveFunction(ContentKeyFunctions.MappingCancelEraseDecal);
        context.RemoveFunction(ContentKeyFunctions.MappingOpenContextMenu);
        context.RemoveFunction(MappingKeyFunctions.MappingToggleSelect); // Starlight
        context.RemoveFunction(MappingKeyFunctions.MappingToggleCopy); // Starlight
        context.RemoveFunction(MappingKeyFunctions.MappingToggleMark); // Starlight
        context.RemoveFunction(MappingKeyFunctions.MappingSelect); // Starlight
        context.RemoveFunction(MappingKeyFunctions.MappingPanCamera); // Starlight
        _pan.Cancel(); // Starlight
        _contextEntries.CloseEditWindow(); // Starlight

        _overlays.RemoveOverlay<MappingOverlay>();
        _overlays.RemoveOverlay<MappingSelectionOverlay>(); // Starlight
        _overlays.RemoveOverlay<MappingMarksOverlay>(); // Starlight
        State = CursorState.None; // Starlight: don't come back to a half-finished selection

        base.Shutdown();
    }

    private void EnsureSetup()
    {
        if (_setup)
            return;

        _setup = true;

        _entityMenuController = UserInterfaceManager.GetUIController<EntityMenuUIController>();

        _contentEye = _entityManager.System<ContentEyeSystem>(); // Starlight
        _pan = _entityManager.System<MappingCameraPanSystem>(); // Starlight
        _decal = _entityManager.System<DecalPlacementSystem>();
        _map = _entityManager.System<SharedMapSystem>();
        _sprite = _entityManager.System<SpriteSystem>();
        _transform = _entityManager.System<TransformSystem>();
        _verbs = _entityManager.System<VerbSystem>();
        _favouriteList = new MappingFavourites(); // Starlight
        _contextEntries = new MappingContextMenuEntries(PickTile, PickDecal); // Starlight
        ReloadPrototypes();
    }

    private void ReloadPrototypes()
    {
        // Starlight begin: start from scratch, or a reload adds a second copy of every category and keeps
        // entries for prototypes that no longer exist
        _prototypes.Clear();
        _allPrototypes.Clear();
        _allPrototypesDict.Clear();
        _idDict.Clear();
        // Starlight end

        var entities = new MappingPrototype(null, Loc.GetString("mapping-entities")) { Children = new List<MappingPrototype>() };
        _prototypes.Add(entities);

        var mappings = new Dictionary<string, MappingPrototype>();
        foreach (var entity in _prototypeManager.EnumeratePrototypes<EntityPrototype>())
        {
            Register(entity, entity.ID, entities);
        }

        Sort(mappings, entities);
        mappings.Clear();

        var tiles = new MappingPrototype(null, Loc.GetString("mapping-tiles")) { Children = new List<MappingPrototype>() };
        _prototypes.Add(tiles);

        foreach (var tile in _prototypeManager.EnumeratePrototypes<ContentTileDefinition>())
        {
            Register(tile, tile.ID, tiles);
        }

        Sort(mappings, tiles);
        mappings.Clear();

        var decals = new MappingPrototype(null, Loc.GetString("mapping-decals")) { Children = new List<MappingPrototype>() };
        _prototypes.Add(decals);

        foreach (var decal in _prototypeManager.EnumeratePrototypes<DecalPrototype>())
        {
            Register(decal, decal.ID, decals);
        }

        Sort(mappings, decals);
        mappings.Clear();

        // Starlight begin: Favourites category
        _favourites = new MappingPrototype(null, Loc.GetString("mapping-favourites")) { Children = new List<MappingPrototype>() };
        _prototypes.Add(_favourites);
        RebuildFavourites();
        // Starlight end
    }

    // Starlight begin: Favourites category
    /// <summary>
    /// Fills the Favourites category from the saved list. Its entries are flat copies of the real
    /// buttons' data, so they don't expand into child prototypes and selecting one doesn't move the main tree.
    /// </summary>
    private void RebuildFavourites()
    {
        // Reuse existing entries so a selected favourite stays selected when the list is rebuilt.
        var children = _favourites.Children ??= new List<MappingPrototype>();
        var previous = children.ToDictionary(c => c.Prototype!);
        children.Clear();

        foreach (var (type, id) in _favouriteList.Entries)
        {
            if (!_idDict.TryGetValue(type, out var ids) ||
                !ids.TryGetValue(id, out var original) ||
                original.Prototype == null)
            {
                continue;
            }

            if (!previous.TryGetValue(original.Prototype, out var favourite))
            {
                favourite = new MappingPrototype(original.Prototype, original.Name)
                {
                    Parents = new List<MappingPrototype> { _favourites },
                };
            }

            children.Add(favourite);
        }
    }

    private void OnPrototypeRightClicked(MappingSpawnButton button, IPrototype prototype)
    {
        var inFavourites = button.Prototype?.Parents?.Contains(_favourites) == true;
        var changed = inFavourites
            ? _favouriteList.Remove(prototype)
            : _favouriteList.Add(prototype);

        if (!changed)
            return;

        if (inFavourites && Screen.Prototypes.Selected == button)
            Deselect();

        RebuildFavourites();
        RefreshFavouritesButton();
    }

    /// <summary>
    /// Replaces the Favourites button in the list with a fresh one, keeping its position and whether it was expanded.
    /// </summary>
    private void RefreshFavouritesButton()
    {
        var list = Screen.Prototypes.PrototypeList;
        if (list.Children.OfType<MappingSpawnButton>().FirstOrDefault(b => b.Prototype == _favourites) is not { } old)
            return;

        var index = old.GetPositionInParent();
        var expanded = old.CollapseButton.Pressed;
        list.RemoveChild(old);

        var button = Screen.Prototypes.Insert(list, _favourites, true);
        button.SetPositionInParent(index);

        if (expanded)
            UnCollapse(button);
    }
    // Starlight end

    private void Sort(Dictionary<string, MappingPrototype> prototypes, MappingPrototype topLevel)
    {
        static int Compare(MappingPrototype a, MappingPrototype b)
        {
            return string.Compare(a.Name, b.Name, OrdinalIgnoreCase);
        }

        topLevel.Children ??= new List<MappingPrototype>();

        foreach (var prototype in prototypes.Values)
        {
            if (prototype.Parents == null && prototype != topLevel)
            {
                prototype.Parents = new List<MappingPrototype> { topLevel };
                topLevel.Children.Add(prototype);
            }

            prototype.Parents?.Sort(Compare);
            prototype.Children?.Sort(Compare);
        }

        topLevel.Children.Sort(Compare);
    }

    private MappingPrototype? Register<T>(T? prototype, string id, MappingPrototype topLevel) where T : class, IPrototype, IInheritingPrototype
    {
        {
            if (prototype == null &&
                _prototypeManager.TryIndex(id, out prototype) &&
                prototype is EntityPrototype entity)
            {
                if (entity.HideSpawnMenu || entity.Abstract)
                    prototype = null;
            }
        }

        if (prototype == null)
        {
            if (!_prototypeManager.TryGetMapping(typeof(T), id, out var node))
            {
                _sawmill.Error($"No {nameof(T)} found with id {id}");
                return null;
            }

            var ids = _idDict.GetOrNew(typeof(T));
            if (ids.TryGetValue(id, out var mapping))
            {
                return mapping;
            }
            else
            {
                var name = node.TryGet("name", out ValueDataNode? nameNode)
                    ? nameNode.Value
                    : id;

                if (node.TryGet("suffix", out ValueDataNode? suffix))
                    name = $"{name} [{suffix.Value}]";

                mapping = new MappingPrototype(prototype, name);
                _allPrototypes.Add(mapping);
                ids.Add(id, mapping);

                if (node.TryGet("parent", out ValueDataNode? parentValue))
                {
                    var parent = Register<T>(null, parentValue.Value, topLevel);

                    if (parent != null)
                    {
                        mapping.Parents ??= new List<MappingPrototype>();
                        mapping.Parents.Add(parent);
                        parent.Children ??= new List<MappingPrototype>();
                        parent.Children.Add(mapping);
                    }
                }
                else if (node.TryGet("parent", out SequenceDataNode? parentSequence))
                {
                    foreach (var parentNode in parentSequence.Cast<ValueDataNode>())
                    {
                        var parent = Register<T>(null, parentNode.Value, topLevel);

                        if (parent != null)
                        {
                            mapping.Parents ??= new List<MappingPrototype>();
                            mapping.Parents.Add(parent);
                            parent.Children ??= new List<MappingPrototype>();
                            parent.Children.Add(mapping);
                        }
                    }
                }
                else
                {
                    topLevel.Children ??= new List<MappingPrototype>();
                    topLevel.Children.Add(mapping);
                    mapping.Parents ??= new List<MappingPrototype>();
                    mapping.Parents.Add(topLevel);
                }

                return mapping;
            }
        }
        else
        {
            var ids = _idDict.GetOrNew(typeof(T));
            if (ids.TryGetValue(id, out var mapping))
            {
                return mapping;
            }
            else
            {
                var entity = prototype as EntityPrototype;
                var name = entity?.Name ?? prototype.ID;

                if (!string.IsNullOrWhiteSpace(entity?.EditorSuffix))
                    name = $"{name} [{entity.EditorSuffix}]";

                mapping = new MappingPrototype(prototype, name);
                _allPrototypes.Add(mapping);
                _allPrototypesDict.Add(prototype, mapping);
                ids.Add(prototype.ID, mapping);
            }

            if (prototype.Parents == null)
            {
                topLevel.Children ??= new List<MappingPrototype>();
                topLevel.Children.Add(mapping);
                mapping.Parents ??= new List<MappingPrototype>();
                mapping.Parents.Add(topLevel);
                return mapping;
            }

            foreach (var parentId in prototype.Parents)
            {
                var parent = Register<T>(null, parentId, topLevel);

                if (parent != null)
                {
                    mapping.Parents ??= new List<MappingPrototype>();
                    mapping.Parents.Add(parent);
                    parent.Children ??= new List<MappingPrototype>();
                    parent.Children.Add(mapping);
                }
            }

            return mapping;
        }
    }

    private void OnPlacementChanged(object? sender, EventArgs e)
    {
        _updatePlacement = true;
    }

    // Starlight begin: scroll-wheel zoom
    private void OnViewportMouseWheel(GUIMouseWheelEventArgs args)
    {
        // Only zoom over the game view itself, not over a widget drawn on top of it (hotbar, tool bar).
        if (UserInterfaceManager.CurrentlyHovered is not IViewportControl)
            return;

        if (_player.LocalEntity is not { } player ||
            !_entityManager.TryGetComponent(player, out ContentEyeComponent? eye))
        {
            return;
        }

        // Scrolling up (positive delta) zooms in, which is a smaller zoom value.
        var zoom = eye.TargetZoom * MathF.Pow(ScrollZoomStep, -args.Delta.Y);
        zoom = Vector2.Clamp(zoom, SharedContentEyeSystem.MinZoom, ScrollMaxZoom);

        _contentEye.RequestZoom(player, zoom, ignoreLimit: true, scalePvs: true, eye);
        args.Handle();
    }
    // Starlight end

    protected override void OnKeyBindStateChanged(ViewportBoundKeyEventArgs args)
    {
        if (args.Viewport == null)
            base.OnKeyBindStateChanged(new ViewportBoundKeyEventArgs(args.KeyEventArgs, Viewport.Viewport));
        else
            base.OnKeyBindStateChanged(args);
    }

    private void OnSearch(LineEditEventArgs args)
    {
        if (string.IsNullOrEmpty(args.Text))
        {
            Screen.Prototypes.PrototypeList.Visible = true;
            Screen.Prototypes.SearchList.Visible = false;
            return;
        }

        var matches = new List<MappingPrototype>();
        foreach (var prototype in _allPrototypes)
        {
            if (prototype.Name.Contains(args.Text, OrdinalIgnoreCase))
                matches.Add(prototype);
        }

        matches.Sort(static (a, b) => string.Compare(a.Name, b.Name, OrdinalIgnoreCase));

        Screen.Prototypes.PrototypeList.Visible = false;
        Screen.Prototypes.SearchList.Visible = true;
        Screen.Prototypes.Search(matches);
    }

    private void OnCollapseAll(ButtonEventArgs args)
    {
        foreach (var child in Screen.Prototypes.PrototypeList.Children)
        {
            if (child is not MappingSpawnButton button)
                continue;

            Collapse(button);
        }

        Screen.Prototypes.ScrollContainer.SetScrollValue(new Vector2(0, 0));
    }

    private void OnClearSearch(ButtonEventArgs obj)
    {
        Screen.Prototypes.SearchBar.Text = string.Empty;
        OnSearch(new LineEditEventArgs(Screen.Prototypes.SearchBar, string.Empty));
    }

    private void OnGetData(IPrototype prototype, List<Texture> textures)
    {
        switch (prototype)
        {
            case EntityPrototype entity:
                textures.AddRange(_sprite.GetPrototypeTextures(entity).Select(t => t.Default));
                break;
            case DecalPrototype decal:
                textures.Add(_sprite.Frame0(decal.Sprite));
                break;
            case ContentTileDefinition tile:
                if (tile.Sprite?.ToString() is { } sprite)
                    textures.Add(_resources.GetResource<TextureResource>(sprite).Texture);
                break;
        }
    }

    private void OnSelected(MappingPrototype mapping)
    {
        if (mapping.Prototype == null)
            return;

        if (IsSelecting) // Starlight: choosing something to place leaves the Select or Copy tool
            DisableSelect();

        var chain = new Stack<MappingPrototype>();
        chain.Push(mapping);

        var parent = mapping.Parents?.FirstOrDefault();
        while (parent != null)
        {
            chain.Push(parent);
            parent = parent.Parents?.FirstOrDefault();
        }

        _lastClicked = null;

        Control? last = null;
        var children = Screen.Prototypes.PrototypeList.Children;
        foreach (var prototype in chain)
        {
            foreach (var child in children)
            {
                if (child is MappingSpawnButton button &&
                    button.Prototype == prototype)
                {
                    UnCollapse(button);
                    OnSelected(button, prototype.Prototype);
                    children = button.ChildrenPrototypes.Children;
                    last = child;
                    break;
                }
            }
        }

        if (last != null && Screen.Prototypes.PrototypeList.Visible)
            _scrollTo = last;
    }

    private void OnSelected(MappingSpawnButton button, IPrototype? prototype)
    {
        var time = _timing.CurTime;
        if (prototype is DecalPrototype)
            Screen.SelectDecal(prototype.ID);

        // Double-click functionality if it's collapsible.
        if (_lastClicked is { } lastClicked &&
            lastClicked.Button == button &&
            lastClicked.At > time - TimeSpan.FromSeconds(0.333) &&
            string.IsNullOrEmpty(Screen.Prototypes.SearchBar.Text) &&
            button.CollapseButton.Visible)
        {
            button.CollapseButton.Pressed = !button.CollapseButton.Pressed;
            ToggleCollapse(button);
            button.Button.Pressed = true;
            Screen.Prototypes.Selected = button;
            _lastClicked = null;
            return;
        }

        // Toggle if it's the same button (at least if we just unclicked it).
        if (!button.Button.Pressed && button.Prototype?.Prototype != null && _lastClicked?.Button == button)
        {
            _lastClicked = null;
            Deselect();
            return;
        }

        _lastClicked = (time, button);

        if (button.Prototype == null)
            return;

        if (Screen.Prototypes.Selected is { } oldButton &&
            oldButton != button)
        {
            Deselect();
        }

        Screen.EntityContainer.Visible = false;
        Screen.DecalContainer.Visible = false;

        switch (prototype)
        {
            case EntityPrototype entity:
            {
                var placementId = Screen.EntityPlacementMode.SelectedId;

                var placement = new PlacementInformation
                {
                    PlacementOption = placementId > 0 ? EntitySpawnWindow.InitOpts[placementId] : entity.PlacementMode,
                    EntityType = entity.ID,
                    IsTile = false
                };

                Screen.EntityContainer.Visible = true;
                _decal.SetActive(false);
                _placement.BeginPlacing(placement);
                break;
            }
            case DecalPrototype decal:
                _placement.Clear();

                _decal.SetActive(true);
                _decal.UpdateDecalInfo(decal.ID, Color.White, 0, true, 0, false);
                Screen.DecalContainer.Visible = true;
                break;
            case ContentTileDefinition tile:
            {
                var placement = new PlacementInformation
                {
                    PlacementOption = nameof(AlignTileMapping), // Starlight edit: was "AlignTileAny", which leaves new grids off the tile lattice
                    TileType = tile.TileId,
                    IsTile = true
                };

                _decal.SetActive(false);
                _placement.BeginPlacing(placement);
                break;
            }
            default:
                _placement.Clear();
                break;
        }

        Screen.Prototypes.Selected = button;

        button.Button.Pressed = true;
    }

    private void Deselect()
    {
        if (Screen.Prototypes.Selected is { } selected)
        {
            selected.Button.Pressed = false;
            Screen.Prototypes.Selected = null;

            if (selected.Prototype?.Prototype is DecalPrototype)
            {
                _decal.SetActive(false);
                Screen.DecalContainer.Visible = false;
            }

            if (selected.Prototype?.Prototype is EntityPrototype)
            {
                _placement.Clear();
            }

            if (selected.Prototype?.Prototype is ContentTileDefinition)
            {
                _placement.Clear();
            }
        }
    }

    private void OnCollapseToggled(MappingSpawnButton button, ButtonToggledEventArgs args)
    {
        ToggleCollapse(button);
    }

    private void OnPickPressed(ButtonEventArgs args)
    {
        if (args.Button.Pressed)
            EnablePick();
        else
            DisablePick();
    }

    private void OnDeletePressed(ButtonEventArgs obj)
    {
        if (obj.Button.Pressed)
            EnableDelete();
        else
            DisableDelete();
    }

    private void OnEntityReplacePressed(ButtonToggledEventArgs args)
    {
        _placement.Replacement = args.Pressed;
    }

    private void OnEntityPlacementSelected(ItemSelectedEventArgs args)
    {
        Screen.EntityPlacementMode.SelectId(args.Id);

        if (_placement.CurrentMode != null)
        {
            var placement = new PlacementInformation
            {
                PlacementOption = EntitySpawnWindow.InitOpts[args.Id],
                EntityType = _placement.CurrentPermission!.EntityType,
                TileType = _placement.CurrentPermission.TileType,
                Range = 2,
                IsTile = _placement.CurrentPermission.IsTile,
            };

            _placement.BeginPlacing(placement);
        }
    }

    private void OnEraseEntityPressed(ButtonEventArgs args)
    {
        if (args.Button.Pressed == _placement.Eraser)
            return;

        if (args.Button.Pressed)
            EnableEraser();
        else
            DisableEraser();
    }

    private void OnEraseDecalPressed(ButtonToggledEventArgs args)
    {
        _placement.Clear();
        Deselect();
        Screen.EraseEntityButton.Pressed = false;
        _updatePlacement = true;
        _updateEraseDecal = args.Pressed;
    }

    private void EnableEraser(bool removeTiles = false) // Starlight: removeTiles
    {
        // Starlight begin: the Delete tool also removes tiles; the Erase Entity button doesn't
        if (_placement.Eraser)
        {
            if (!removeTiles || _eraserRemovesTiles)
                return;

            // Already erasing entities only, so restart the eraser with tile removal.
            _placement.ToggleEraser();
        }

        _placement.Clear();
        _eraserRemovesTiles = removeTiles;
        if (removeTiles)
            _placement.ToggleEraserHijacked(new MappingEraserHijack(GetHoveredEntity));
        else
            _placement.ToggleEraser();
        // Starlight end
        Screen.EntityPlacementMode.Disabled = true;
        Screen.EraseDecalButton.Pressed = false;
        Deselect();
    }

    private void DisableEraser()
    {
        if (!_placement.Eraser)
            return;

        _placement.ToggleEraser();
        Screen.EntityPlacementMode.Disabled = false;
    }

    private void EnablePick()
    {
        Screen.UnPressActionsExcept(Screen.Pick);
        State = CursorState.Pick;
    }

    private void DisablePick()
    {
        Screen.Pick.Pressed = false;
        State = CursorState.None;
    }

    private void EnableDelete()
    {
        Screen.UnPressActionsExcept(Screen.Delete);
        State = CursorState.Delete;
        EnableEraser(removeTiles: true); // Starlight
    }

    private void DisableDelete()
    {
        Screen.Delete.Pressed = false;
        State = CursorState.None;
        DisableEraser();
    }

    // Starlight begin: middle-mouse drag moves the view
    private bool HandlePanDown(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        _pan.StartDrag();
        return true;
    }

    private bool HandlePanUp(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        // The middle button also rotates what's being placed. That binding never sees the press, so a click that
        // didn't drag rotates here instead: the Select tool's picked-up selection, or else what's being placed.
        if (_pan.EndDrag())
            return true;

        if (IsSelecting && _selection.Rotate())
            return true;

        // With the Mark tool, a middle-click removes the marks under the cursor whole.
        if (State == CursorState.Mark)
        {
            _markTool.RemoveAt(_transform.ToMapCoordinates(coords));
            return true;
        }

        if (_placement is PlacementManager { IsActive: true, Eraser: false } placement)
            placement.Rotate();

        return true;
    }
    // Starlight end

    // Starlight begin: the Delete tool's Ctrl+drag rectangle also removes tiles
    /// <summary>
    /// The engine's rectangle eraser only removes entities. When the Delete tool's eraser is about to finish a
    /// rectangle, asks the server to clear the tiles in the same rectangle. Never handles the click, so the placement
    /// manager still erases the entities.
    /// </summary>
    private bool HandleEraseRectTiles(in PointerInputCmdArgs args)
    {
        if (_placement is not PlacementManager { Eraser: true, Hijack: MappingEraserHijack, EraserRect: { } rect } placement)
            return false;

        var centre = _transform.ToCoordinates(new MapCoordinates(rect.Origin, _transform.GetMapId(placement.StartPoint)));
        _entityManager.EntityNetManager.SendSystemNetworkMessage(
            new MappingEraseTilesEvent(_entityManager.GetNetCoordinates(centre), rect.Box.Size, rect.Rotation));
        return false;
    }
    // Starlight end

    // Starlight begin: the Select and Copy tools. Copy is the Select tool placing copies instead of moving.
    /// <summary>Whether the Select or Copy tool is on.</summary>
    private bool IsSelecting => State is CursorState.Select or CursorState.Copy;

    private void OnSelectPressed(ButtonEventArgs args)
    {
        if (args.Button.Pressed)
            EnableSelect(copy: false);
        else
            DisableSelect();
    }

    private void OnCopyPressed(ButtonEventArgs args)
    {
        if (args.Button.Pressed)
            EnableSelect(copy: true);
        else
            DisableSelect();
    }

    private void EnableSelect(bool copy)
    {
        Screen.UnPressActionsExcept(copy ? Screen.Copy : Screen.Select);
        DisableEraser();
        Screen.EraseDecalButton.Pressed = false;
        Deselect();
        _selection.Reset();
        _selection.Copy = copy;
        State = copy ? CursorState.Copy : CursorState.Select;
    }

    private void DisableSelect()
    {
        Screen.Select.Pressed = false;
        Screen.Copy.Pressed = false;
        _selection.Reset();
        if (IsSelecting)
            State = CursorState.None;
    }

    private bool HandleToggleSelect(in PointerInputCmdArgs args)
    {
        if (State == CursorState.Select)
            DisableSelect();
        else
            EnableSelect(copy: false);

        return true;
    }

    private bool HandleToggleCopy(in PointerInputCmdArgs args)
    {
        if (State == CursorState.Copy)
            DisableSelect();
        else
            EnableSelect(copy: true);

        return true;
    }

    private bool HandleSelectDown(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        // The Mark tool drags out its rectangle with the same button.
        if (State == CursorState.Mark)
        {
            _markTool.MouseDown(_transform.ToMapCoordinates(coords));
            return true;
        }

        if (!IsSelecting)
            return false;

        _selection.MouseDown(_transform.ToMapCoordinates(coords));
        return true;
    }

    private bool HandleSelectUp(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        if (State == CursorState.Mark)
        {
            _markTool.MouseUp(_transform.ToMapCoordinates(coords));
            return true;
        }

        if (!IsSelecting)
            return false;

        _selection.MouseUp(_transform.ToMapCoordinates(coords));
        return true;
    }
    // Starlight end

    // Starlight begin: the Mark tool, for notes such as "boring" over parts of the map
    private void OnMarkPressed(ButtonEventArgs args)
    {
        if (args.Button.Pressed)
            EnableMark();
        else
            DisableMark();
    }

    private void OnShowMarksToggled(ButtonToggledEventArgs args)
    {
        _showMarks = args.Pressed;
    }

    private void EnableMark()
    {
        Screen.UnPressActionsExcept(Screen.Mark);
        DisableEraser();
        Screen.EraseDecalButton.Pressed = false;
        Deselect();
        _selection.Reset();
        _markTool.Reset();
        State = CursorState.Mark;

        // Marks being put down should be seen.
        _showMarks = true;
        Screen.ShowMarks.Pressed = true;
    }

    private void DisableMark()
    {
        Screen.Mark.Pressed = false;
        _markTool.Reset();
        if (State == CursorState.Mark)
            State = CursorState.None;
    }

    private bool HandleToggleMark(in PointerInputCmdArgs args)
    {
        if (State == CursorState.Mark)
            DisableMark();
        else
            EnableMark();

        return true;
    }

    /// <summary>
    /// With the Mark tool on, right-click stops a drag, or else cuts the tile under the cursor out of the marks over
    /// it. Returns false if it did neither, so the click does what it otherwise would.
    /// </summary>
    private bool HandleMarkRightClick(EntityCoordinates coords)
    {
        if (State != CursorState.Mark)
            return false;

        return _markTool.Cancel() || _markTool.CutAt(_transform.ToMapCoordinates(coords));
    }
    // Starlight end

    private bool HandleMappingUnselect(in PointerInputCmdArgs args)
    {
        // Starlight: right-click drops a selection the Select or Copy tool is holding
        if (IsSelecting && _selection.Cancel())
            return true;

        // Starlight: with the Mark tool, right-click stops a drag or cuts a tile out of the marks under the cursor
        if (HandleMarkRightClick(args.Coordinates))
            return true;

        if (Screen.Prototypes.Selected is not { Prototype.Prototype: DecalPrototype })
            return false;

        Deselect();
        return true;
    }

    private bool HandleSaveMap(in PointerInputCmdArgs args)
    {
#if FULL_RELEASE
        return false;
#else
        if (!_admin.IsAdmin(true) || !_admin.HasFlag(AdminFlags.Host))
            return false;

        SaveMap();
        return true;
#endif
    }

    private bool HandleEnablePick(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        EnablePick();
        return true;
    }

    private bool HandleDisablePick(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        DisablePick();
        return true;
    }

    private bool HandleEnableDelete(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        EnableDelete();
        return true;
    }

    private bool HandleDisableDelete(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        DisableDelete();
        return true;
    }

    private bool HandlePick(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        if (State != CursorState.Pick)
            return false;

        MappingPrototype? button = null;

        // Try and get tile under it
        // TODO: Separate mode for decals.
        if (!uid.IsValid())
        {
            var mapPos = _transform.ToMapCoordinates(coords);

            if (_map.TryFindGridAt(mapPos, out var gridUid, out var grid) &&
                _entityManager.System<SharedMapSystem>().TryGetTileRef(gridUid, grid, coords, out var tileRef) &&
                _allPrototypesDict.TryGetValue(_entityManager.System<TurfSystem>().GetContentTileDefinition(tileRef), out button))
            {
                OnSelected(button);
                return true;
            }
        }

        if (button == null)
        {
            if (uid == EntityUid.Invalid ||
                _entityManager.GetComponentOrNull<MetaDataComponent>(uid) is not { EntityPrototype: { } prototype } ||
                !_allPrototypesDict.TryGetValue(prototype, out button))
            {
                // we always block other input handlers if pick mode is enabled
                // this makes you not accidentally place something in space because you
                // miss-clicked while holding down the pick hotkey
                return true;
            }

            // Selected an entity
            OnSelected(button);

            // Match rotation
            _placement.Direction = _entityManager.GetComponent<TransformComponent>(uid).LocalRotation.GetDir();
        }

        return true;
    }

    // Starlight begin: Pick from the right-click menu's tile and decal entries
    private void PickTile(ContentTileDefinition tile)
    {
        if (_allPrototypesDict.TryGetValue(tile, out var button))
            OnSelected(button);
    }

    /// <summary>Selects the decal's prototype for placing, with the decal's colour, rotation and settings.</summary>
    private void PickDecal(Decal decal)
    {
        if (!_prototypeManager.TryIndex<DecalPrototype>(decal.Id, out var prototype) ||
            !_allPrototypesDict.TryGetValue(prototype, out var button))
        {
            return;
        }

        OnSelected(button);
        Screen.SetDecalSettings(decal);
    }
    // Starlight end

    private bool HandleEditorCancelPlace(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        if (!Screen.EraseDecalButton.Pressed)
            return false;

        _entityNetwork.SendSystemNetworkMessage(new RequestDecalRemovalEvent(_entityManager.GetNetCoordinates(coords)));
        return true;
    }

    private bool HandleCancelEraseDecal(in PointerInputCmdArgs args)
    {
        if (!Screen.EraseDecalButton.Pressed)
            return false;

        Screen.EraseDecalButton.Pressed = false;
        return true;
    }

    private async void SaveMap()
    {
        await _mapping.SaveMap();
    }

    private void ToggleCollapse(MappingSpawnButton button)
    {
        if (button.CollapseButton.Pressed)
        {
            if (button.Prototype?.Children != null)
            {
                foreach (var child in button.Prototype.Children)
                {
                    Screen.Prototypes.Insert(button.ChildrenPrototypes, child, true);
                }
            }

            button.CollapseButton.Label.Text = "▼";
        }
        else
        {
            button.ChildrenPrototypes.RemoveAllChildren();
            button.CollapseButton.Label.Text = "▶";
        }
    }

    private void Collapse(MappingSpawnButton button)
    {
        if (!button.CollapseButton.Pressed)
            return;

        button.CollapseButton.Pressed = false;
        ToggleCollapse(button);
    }


    private void UnCollapse(MappingSpawnButton button)
    {
        if (button.CollapseButton.Pressed)
            return;

        button.CollapseButton.Pressed = true;
        ToggleCollapse(button);
    }

    public EntityUid? GetHoveredEntity()
    {
        if (UserInterfaceManager.CurrentlyHovered is not IViewportControl viewport ||
            _input.MouseScreenPosition is not { IsValid: true } position)
        {
            return null;
        }

        var mapPos = viewport.PixelToMap(position.Position);
        return GetClickedEntity(mapPos);
    }

    public override void FrameUpdate(FrameEventArgs e)
    {
        if (_updatePlacement)
        {
            _updatePlacement = false;

            if (!_placement.IsActive && _decal.GetActiveDecal().Decal == null)
                Deselect();

            Screen.EraseEntityButton.Pressed = _placement.Eraser;
            Screen.EraseDecalButton.Pressed = _updateEraseDecal;
            Screen.EntityPlacementMode.Disabled = _placement.Eraser;
        }

        if (_scrollTo is not { } scrollTo)
            return;

        // this is not ideal but we wait until the control's height is computed to use
        // its position to scroll to
        if (scrollTo.Height > 0 && Screen.Prototypes.PrototypeList.Visible)
        {
            var y = scrollTo.GlobalPosition.Y - Screen.Prototypes.ScrollContainer.Height / 2 + scrollTo.Height;
            var scroll = Screen.Prototypes.ScrollContainer;
            scroll.SetScrollValue(scroll.GetScrollValue() + new Vector2(0, y));
            _scrollTo = null;
        }
    }


    // TODO this doesn't handle pressing down multiple state hotkeys at the moment
    public enum CursorState
    {
        None,
        Pick,
        Delete,
        Select, // Starlight
        Copy, // Starlight
        Mark, // Starlight
    }
}
