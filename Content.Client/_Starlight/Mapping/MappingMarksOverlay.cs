using System.Numerics;
using Content.Client._Starlight.Overlay.Overlays;
using Content.Shared._Starlight.Mapping;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._Starlight.Mapping;

/// <summary>
/// Draws the mapping editor's marks (<see cref="MappingMarksComponent"/>) above everything else: a box over the world,
/// entities, lighting and FOV, and its text in screen space so it stays sharp at any zoom. Also draws the Mark tool's
/// rectangle while it's being dragged.
/// </summary>
public sealed partial class MappingMarksOverlay : Robust.Client.Graphics.Overlay
{
    private static readonly Color MarkFill = new(1f, 0.55f, 0.1f, 0.25f);
    private static readonly Color MarkOutline = new(1f, 0.55f, 0.1f, 0.9f);
    private static readonly Color TextColor = new(1f, 0.85f, 0.6f);
    private static readonly TextOutline LabelOutline = new(2f, Color.Black);

    // Text sizes, in steps so a font isn't made for every zoom level.
    private const int FontStep = 4;
    private const int MinFontSize = 8;
    private const int MaxFontSize = 64;

    // How much of a mark's width and height the text may take up.
    private const float TextWidthShare = 0.8f;
    private const float TextHeightShare = 0.5f;

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IResourceCache _resources = default!;

    private readonly SharedTransformSystem _xform;
    private readonly MappingMarkTool _tool;
    private readonly Func<bool> _showMarks;
    private readonly Func<bool> _toolActive;
    private readonly FontResource _fontResource;
    private readonly Dictionary<int, Font> _fonts = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpace | OverlaySpace.ScreenSpace;

    public MappingMarksOverlay(MappingMarkTool tool, Func<bool> showMarks, Func<bool> toolActive)
    {
        IoCManager.InjectDependencies(this);
        _xform = _entities.System<SharedTransformSystem>();
        _tool = tool;
        _showMarks = showMarks;
        _toolActive = toolActive;
        _fontResource = _resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf");
        ZIndex = (int) OverlayZIndexes.MappingMarks;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        switch (args.Space)
        {
            case OverlaySpace.WorldSpace:
                if (_showMarks())
                    DrawMarks(args.WorldHandle, args.MapId);
                if (_toolActive())
                    DrawDrag(args.WorldHandle, args.MapId);
                break;
            case OverlaySpace.ScreenSpace:
                if (_showMarks())
                    DrawText(args.ScreenHandle, args.MapId);
                break;
        }
    }

    private void DrawMarks(DrawingHandleWorld handle, MapId mapId)
    {
        var query = _entities.AllEntityQueryEnumerator<MappingMarksComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out _, out var marks, out var grid, out var xform))
        {
            if (xform.MapID != mapId)
                continue;

            handle.SetTransform(_xform.GetWorldMatrix(xform));
            foreach (var mark in marks.Marks)
            {
                if (mark.Holes.Count == 0)
                {
                    var box = Bounds(mark.Min, mark.Max, grid.TileSize);
                    handle.DrawRect(box, MarkFill);
                    handle.DrawRect(box, MarkOutline, filled: false);
                }
                else
                {
                    DrawWithHoles(handle, mark, grid.TileSize);
                }
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    /// <summary>
    /// Draws a mark with tiles cut out of it: the fill in runs of tiles along each row, and the outline along every
    /// edge between a tile it covers and one it doesn't.
    /// </summary>
    private static void DrawWithHoles(DrawingHandleWorld handle, MappingMark mark, ushort tileSize)
    {
        for (var y = mark.Min.Y; y <= mark.Max.Y; y++)
        {
            int? runStart = null;
            for (var x = mark.Min.X; x <= mark.Max.X + 1; x++)
            {
                var covered = x <= mark.Max.X && mark.Contains(new Vector2i(x, y));
                if (covered)
                {
                    runStart ??= x;
                    continue;
                }

                if (runStart is not { } start)
                    continue;

                handle.DrawRect(new Box2(start * tileSize, y * tileSize, x * tileSize, (y + 1) * tileSize), MarkFill);
                runStart = null;
            }
        }

        for (var y = mark.Min.Y; y <= mark.Max.Y; y++)
        {
            for (var x = mark.Min.X; x <= mark.Max.X; x++)
            {
                var tile = new Vector2i(x, y);
                if (!mark.Contains(tile))
                    continue;

                var left = x * tileSize;
                var right = (x + 1) * tileSize;
                var bottom = y * tileSize;
                var top = (y + 1) * tileSize;

                if (!mark.Contains(tile + Vector2i.Left))
                    handle.DrawLine(new Vector2(left, bottom), new Vector2(left, top), MarkOutline);
                if (!mark.Contains(tile + Vector2i.Right))
                    handle.DrawLine(new Vector2(right, bottom), new Vector2(right, top), MarkOutline);
                if (!mark.Contains(tile + Vector2i.Down))
                    handle.DrawLine(new Vector2(left, bottom), new Vector2(right, bottom), MarkOutline);
                if (!mark.Contains(tile + Vector2i.Up))
                    handle.DrawLine(new Vector2(left, top), new Vector2(right, top), MarkOutline);
            }
        }
    }

    private void DrawDrag(DrawingHandleWorld handle, MapId mapId)
    {
        if (!_tool.Dragging)
            return;

        _tool.Update(_eye.PixelToMap(_input.MouseScreenPosition));

        // Dragged from space and not over a grid yet: show the area in world space.
        if (_tool.SpaceDrag is { } spaceDrag)
        {
            if (spaceDrag.Map == mapId)
                handle.DrawRect(spaceDrag.Area, MarkOutline, filled: false);
            return;
        }

        if (!_entities.TryGetComponent(_tool.Grid, out MapGridComponent? grid) ||
            !_entities.TryGetComponent(_tool.Grid, out TransformComponent? xform) ||
            xform.MapID != mapId)
        {
            return;
        }

        var box = Bounds(_tool.Min, _tool.Max, grid.TileSize);
        handle.SetTransform(_xform.GetWorldMatrix(xform));
        handle.DrawRect(box, MarkFill);
        handle.DrawRect(box, _tool.TooLarge ? Color.Red : MarkOutline, filled: false);
        handle.SetTransform(Matrix3x2.Identity);
    }

    private void DrawText(DrawingHandleScreen handle, MapId mapId)
    {
        var query = _entities.AllEntityQueryEnumerator<MappingMarksComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out _, out var marks, out var grid, out var xform))
        {
            if (xform.MapID != mapId)
                continue;

            var matrix = _xform.GetWorldMatrix(xform);
            foreach (var mark in marks.Marks)
            {
                // The mark's corners on screen. The grid or the view may be turned, so take the box around them.
                var box = Bounds(mark.Min, mark.Max, grid.TileSize);
                var a = _eye.WorldToScreen(Vector2.Transform(box.BottomLeft, matrix));
                var b = _eye.WorldToScreen(Vector2.Transform(box.BottomRight, matrix));
                var c = _eye.WorldToScreen(Vector2.Transform(box.TopRight, matrix));
                var d = _eye.WorldToScreen(Vector2.Transform(box.TopLeft, matrix));
                var screenBox = new Box2(
                    Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d)),
                    Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d)));

                DrawLabel(handle, Loc.GetString(LabelId(mark.Kind)), screenBox);
            }
        }
    }

    /// <summary>Draws the text in the middle of the box, as large as fits, or not at all if it can't be read.</summary>
    private void DrawLabel(DrawingHandleScreen handle, string text, Box2 box)
    {
        // Measure at the largest size, then scale down to fit.
        var full = handle.GetDimensions(GetFont(MaxFontSize), text, 1f);
        if (full.X <= 0 || full.Y <= 0)
            return;

        var fit = MathF.Min(box.Width * TextWidthShare / full.X, box.Height * TextHeightShare / full.Y);
        var size = (int) MathF.Floor(MaxFontSize * MathF.Min(fit, 1f) / FontStep) * FontStep;
        if (size < MinFontSize)
            return;

        var font = GetFont(size);
        var dimensions = handle.GetDimensions(font, text, 1f);
        handle.DrawString(font, box.Center - dimensions / 2, text, 1f, TextColor, LabelOutline);
    }

    private Font GetFont(int size)
    {
        if (!_fonts.TryGetValue(size, out var font))
        {
            font = new VectorFont(_fontResource, size);
            _fonts[size] = font;
        }

        return font;
    }

    private static string LabelId(MappingMarkKind kind) => kind switch
    {
        MappingMarkKind.Boring => "mapping-mark-boring",
        _ => "mapping-mark-boring",
    };

    private static Box2 Bounds(Vector2i min, Vector2i max, ushort tileSize) =>
        new((Vector2) min * tileSize, (Vector2) (max + Vector2i.One) * tileSize);
}
