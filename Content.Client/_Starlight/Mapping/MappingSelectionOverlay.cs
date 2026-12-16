using System.Numerics;
using Content.Shared._Starlight.Mapping;
using Content.Shared.Decals;
using Content.Shared.Maps;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._Starlight.Mapping;

/// <summary>
/// Draws the Select and Copy tools: the rectangle while dragging, then a preview of the selection at the cursor while
/// moving it.
/// </summary>
public sealed partial class MappingSelectionOverlay : Robust.Client.Graphics.Overlay
{
    private static readonly Color SelectionFill = new(0.3f, 0.6f, 1f, 0.15f);
    private static readonly Color SelectionOutline = new(0.3f, 0.6f, 1f, 0.9f);
    private static readonly Color VacatedFill = new(0f, 0f, 0f, 0.45f);
    private static readonly Color TileTint = new(1f, 1f, 1f, 0.85f);

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private ITileDefinitionManager _tileDefinitions = default!;

    private readonly SpriteSystem _sprite;
    private readonly SharedTransformSystem _xform;
    private readonly MappingSelectionTool _tool;
    private readonly Func<bool> _isActive;

    private readonly Dictionary<int, Texture?> _tileTextures = new();
    private readonly Dictionary<string, Texture?> _decalTextures = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public MappingSelectionOverlay(MappingSelectionTool tool, Func<bool> isActive)
    {
        IoCManager.InjectDependencies(this);
        _sprite = _entities.System<SpriteSystem>();
        _xform = _entities.System<SharedTransformSystem>();
        _tool = tool;
        _isActive = isActive;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_isActive() || _tool.Phase == MappingSelectionTool.SelectionPhase.Idle)
            return;

        _tool.Update(_eye.PixelToMap(_input.MouseScreenPosition));

        // Dragged from space and not over a grid yet: show the area in world space.
        if (_tool.SpaceDrag is { } spaceDrag)
        {
            if (spaceDrag.Map == args.MapId)
            {
                args.WorldHandle.DrawRect(spaceDrag.Area, SelectionFill);
                args.WorldHandle.DrawRect(spaceDrag.Area, SelectionOutline, filled: false);
            }

            return;
        }

        if (_tool.Phase == MappingSelectionTool.SelectionPhase.Idle ||
            !_entities.TryGetComponent(_tool.Grid, out MapGridComponent? grid) ||
            !_entities.TryGetComponent(_tool.Grid, out TransformComponent? gridXform) ||
            gridXform.MapID != args.MapId)
        {
            return;
        }

        var handle = args.WorldHandle;
        var (_, gridRotation, gridMatrix) = _xform.GetWorldPositionRotationMatrix(gridXform);
        var tileSize = grid.TileSize;
        var bounds = new Box2((Vector2) _tool.Min * tileSize, (Vector2) (_tool.Max + Vector2i.One) * tileSize);
        var outline = _tool.TooLarge ? Color.Red : SelectionOutline;

        handle.SetTransform(gridMatrix);

        if (_tool.Phase == MappingSelectionTool.SelectionPhase.Dragging)
        {
            handle.DrawRect(bounds, SelectionFill);
            handle.DrawRect(bounds, outline, filled: false);
            handle.SetTransform(Matrix3x2.Identity);
            return;
        }

        var offset = _tool.Offset;
        var pivot = _tool.Pivot;
        var turns = _tool.Turns;
        var turnAngle = MappingSelectionTransform.TurnAngle(turns);
        if (!_tool.Copy) // A copy leaves the original where it is.
            handle.DrawRect(bounds, VacatedFill);

        foreach (var (indices, tile) in _tool.Tiles)
        {
            var destination = MappingSelectionTransform.Tile(indices, pivot, turns, offset);
            DrawTile(handle, tile, (Vector2) destination * tileSize, tileSize, turnAngle);
        }

        foreach (var decal in _tool.Decals)
        {
            if (DecalTexture(decal.Id) is not { } texture)
                continue;

            var centre = MappingSelectionTransform.Point(decal.Coordinates + new Vector2(0.5f), pivot, turns, offset, tileSize);
            handle.DrawTexture(texture, centre - new Vector2(0.5f), decal.Angle + turnAngle, decal.Color);
        }

        handle.SetTransform(Matrix3x2.Identity);

        var eyeRotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        foreach (var uid in _tool.Entities)
        {
            if (!_entities.TryGetComponent(uid, out SpriteComponent? sprite) || !sprite.Visible ||
                !_entities.TryGetComponent(uid, out TransformComponent? xform))
            {
                continue;
            }

            var local = MappingSelectionTransform.Point(xform.LocalPosition, pivot, turns, offset, tileSize);
            var worldPosition = Vector2.Transform(local, gridMatrix);
            _sprite.RenderSprite((uid, sprite), handle, eyeRotation,
                gridRotation + xform.LocalRotation + turnAngle, worldPosition);
        }

        var (min, max) = MappingSelectionTransform.Bounds(_tool.Min, _tool.Max, pivot, turns, offset);
        handle.SetTransform(gridMatrix);
        handle.DrawRect(new Box2((Vector2) min * tileSize, (Vector2) (max + Vector2i.One) * tileSize), outline, filled: false);
        handle.SetTransform(Matrix3x2.Identity);
    }

    private void DrawTile(DrawingHandleWorld handle, Tile tile, Vector2 corner, float tileSize, Angle turnAngle)
    {
        if (!_tileTextures.TryGetValue(tile.TypeId, out var texture))
        {
            texture = _tileDefinitions[tile.TypeId] is ContentTileDefinition { Sprite: { } path } &&
                      _resources.TryGetResource<TextureResource>(path, out var resource)
                ? resource.Texture
                : null;
            _tileTextures[tile.TypeId] = texture;
        }

        if (texture == null)
            return;

        // Tile textures are a strip of square variants. Turnable tiles keep their own turn (each step is an
        // anticlockwise quarter turn) on top of the selection's; mirroring isn't previewed.
        var size = texture.Height;
        var variant = tile.Variant < texture.Width / size ? tile.Variant : 0;
        var angle = turnAngle;
        if (_tileDefinitions[tile.TypeId].AllowRotationMirror)
            angle += Angle.FromDegrees(90 * (tile.RotationMirroring % 4));

        var box = new Box2(corner, corner + new Vector2(tileSize));
        handle.DrawTextureRectRegion(texture, new Box2Rotated(box, angle, box.Center), TileTint,
            new UIBox2(variant * size, 0, (variant + 1) * size, size));
    }

    private Texture? DecalTexture(string id)
    {
        if (!_decalTextures.TryGetValue(id, out var texture))
        {
            texture = _prototypes.TryIndex<DecalPrototype>(id, out var prototype) ? _sprite.Frame0(prototype.Sprite) : null;
            _decalTextures[id] = texture;
        }

        return texture;
    }
}
