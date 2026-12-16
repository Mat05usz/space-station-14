using Content.Server.Administration.Managers;
using Content.Shared._Starlight.Mapping;
using Content.Shared.Administration;
using Robust.Shared.Map.Components;

namespace Content.Server._Starlight.Mapping;

/// <summary>
/// Puts down and removes the mapping editor's marks (<see cref="MappingMarksComponent"/>) for the Mark tool, and
/// keeps them when grids are merged.
/// </summary>
public sealed partial class MappingMarksSystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<MappingAddMarkEvent>(OnAddMark);
        SubscribeNetworkEvent<MappingRemoveMarksEvent>(OnRemoveMarks);
        SubscribeNetworkEvent<MappingCutMarksEvent>(OnCutMarks);
    }

    private void OnAddMark(MappingAddMarkEvent ev, EntitySessionEventArgs args)
    {
        if (!_admin.HasAdminFlag(args.SenderSession, AdminFlags.Mapping) ||
            !Enum.IsDefined(ev.Kind) ||
            !TryGetEntity(ev.Grid, out var grid) ||
            !HasComp<MapGridComponent>(grid))
        {
            return;
        }

        var size = Vector2i.ComponentMax(ev.From, ev.To) - Vector2i.ComponentMin(ev.From, ev.To) + Vector2i.One;
        if (size.X > MappingAddMarkEvent.MaxSize || size.Y > MappingAddMarkEvent.MaxSize)
            return;

        AddMark(grid.Value, new MappingMark(ev.From, ev.To, ev.Kind));
    }

    private void OnRemoveMarks(MappingRemoveMarksEvent ev, EntitySessionEventArgs args)
    {
        if (!_admin.HasAdminFlag(args.SenderSession, AdminFlags.Mapping) ||
            !TryGetEntity(ev.Grid, out var grid))
        {
            return;
        }

        RemoveMarksAt(grid.Value, ev.Tile);
    }

    private void OnCutMarks(MappingCutMarksEvent ev, EntitySessionEventArgs args)
    {
        if (!_admin.HasAdminFlag(args.SenderSession, AdminFlags.Mapping) ||
            !TryGetEntity(ev.Grid, out var grid))
        {
            return;
        }

        CutMarksAt(grid.Value, ev.Tile);
    }

    public void AddMark(EntityUid grid, MappingMark mark)
    {
        var comp = EnsureComp<MappingMarksComponent>(grid);
        comp.Marks.Add(mark);
        Dirty(grid, comp);
    }

    /// <summary>Removes, whole, every mark over <paramref name="tile"/>.</summary>
    /// <returns>How many marks were removed.</returns>
    public int RemoveMarksAt(EntityUid grid, Vector2i tile)
    {
        if (!TryComp(grid, out MappingMarksComponent? comp))
            return 0;

        var removed = comp.Marks.RemoveAll(mark => mark.Contains(tile));
        if (removed > 0)
            Changed((grid, comp));

        return removed;
    }

    /// <summary>
    /// Cuts <paramref name="tile"/> out of every mark over it. A mark with no tiles left is removed.
    /// </summary>
    /// <returns>How many marks the tile was cut out of.</returns>
    public int CutMarksAt(EntityUid grid, Vector2i tile)
    {
        if (!TryComp(grid, out MappingMarksComponent? comp))
            return 0;

        var cut = 0;
        foreach (var mark in comp.Marks)
        {
            if (!mark.Contains(tile))
                continue;

            mark.Holes.Add(tile);
            cut++;
        }

        if (cut == 0)
            return 0;

        comp.Marks.RemoveAll(mark => mark.Holes.Count >= mark.Area);
        Changed((grid, comp));
        return cut;
    }

    /// <summary>Removes every mark on the grid.</summary>
    /// <returns>How many marks were removed.</returns>
    public int ClearMarks(EntityUid grid)
    {
        if (!TryComp(grid, out MappingMarksComponent? comp))
            return 0;

        var removed = comp.Marks.Count;
        RemComp(grid, comp);
        return removed;
    }

    /// <summary>
    /// Copies <paramref name="from"/>'s marks onto <paramref name="to"/>, moved by <paramref name="offset"/> tiles: for
    /// a merge, where <paramref name="from"/>'s origin is at <paramref name="offset"/> in <paramref name="to"/>'s tiles.
    /// </summary>
    public void CopyMarks(EntityUid from, EntityUid to, Vector2i offset)
    {
        if (!TryComp(from, out MappingMarksComponent? source) || source.Marks.Count == 0)
            return;

        var target = EnsureComp<MappingMarksComponent>(to);
        foreach (var mark in source.Marks)
        {
            var moved = new MappingMark(mark.Min + offset, mark.Max + offset, mark.Kind);
            foreach (var hole in mark.Holes)
                moved.Holes.Add(hole + offset);

            target.Marks.Add(moved);
        }

        Dirty(to, target);
    }

    // A grid without marks loses the component, so it isn't left in the saved map.
    private void Changed(Entity<MappingMarksComponent> grid)
    {
        if (grid.Comp.Marks.Count == 0)
            RemComp(grid, grid.Comp);
        else
            Dirty(grid);
    }
}
