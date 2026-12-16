using Content.Server.Administration.Managers;
using Content.Server.Decals;
using Content.Shared._Starlight.Mapping;
using Content.Shared.Administration;
using Content.Shared.Decals;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server._Starlight.Mapping;

/// <summary>
/// Edits and removes the tiles and decals picked in the mapping editor's right-click menu.
/// </summary>
public sealed partial class MappingContextMenuSystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private ITileDefinitionManager _tileDefinitions = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<MappingRemoveTileEvent>(OnRemoveTile);
        SubscribeNetworkEvent<MappingRemoveDecalEvent>(OnRemoveDecal);
        SubscribeNetworkEvent<MappingEditTileEvent>(OnEditTile);
        SubscribeNetworkEvent<MappingEditDecalEvent>(OnEditDecal);
    }

    private bool TryGetGrid(ICommonSession session, NetEntity netGrid, out Entity<MapGridComponent> grid)
    {
        grid = default;
        if (!_admin.HasAdminFlag(session, AdminFlags.Mapping) ||
            !TryGetEntity(netGrid, out var uid) ||
            !TryComp(uid, out MapGridComponent? gridComp))
        {
            return false;
        }

        grid = (uid.Value, gridComp);
        return true;
    }

    private void OnRemoveTile(MappingRemoveTileEvent ev, EntitySessionEventArgs args)
    {
        if (TryGetGrid(args.SenderSession, ev.Grid, out var grid))
            _maps.SetTile(grid, grid.Comp, ev.Indices, Tile.Empty);
    }

    private void OnRemoveDecal(MappingRemoveDecalEvent ev, EntitySessionEventArgs args)
    {
        if (TryGetGrid(args.SenderSession, ev.Grid, out var grid))
            _decals.RemoveDecal(grid, ev.Decal);
    }

    private void OnEditTile(MappingEditTileEvent ev, EntitySessionEventArgs args)
    {
        if (TryGetGrid(args.SenderSession, ev.Grid, out var grid))
            EditTile(grid, ev.Indices, ev.Variant, ev.RotationMirroring);
    }

    private void OnEditDecal(MappingEditDecalEvent ev, EntitySessionEventArgs args)
    {
        if (TryGetGrid(args.SenderSession, ev.Grid, out var grid))
            EditDecal(grid, ev.Decal, ev.Color, ev.Angle, ev.ZIndex, ev.Cleanable);
    }

    /// <summary>
    /// Sets the variant, rotation and mirroring of the tile at <paramref name="indices"/>, as far as its definition
    /// allows: a variant it doesn't have becomes its last, and a tile that can't be turned or mirrored stays as it is.
    /// Space stays space.
    /// </summary>
    public void EditTile(Entity<MapGridComponent> grid, Vector2i indices, byte variant, byte rotationMirroring)
    {
        if (!_maps.TryGetTileRef(grid, grid.Comp, indices, out var tileRef) || tileRef.Tile.IsEmpty)
            return;

        var tile = tileRef.Tile;
        var definition = _tileDefinitions[tile.TypeId];
        var newVariant = Math.Min(variant, (byte) Math.Max(definition.Variants - 1, 0));
        var newRotation = definition.AllowRotationMirror ? (byte) (rotationMirroring & 7) : tile.RotationMirroring;

        _maps.SetTile(grid, grid.Comp, indices, new Tile(tile.TypeId, tile.Flags, newVariant, newRotation));
    }

    /// <summary>Sets a decal's colour, rotation, draw depth and whether it's cleanable.</summary>
    public void EditDecal(Entity<MapGridComponent> grid, uint decal, Color? color, Angle angle, int zIndex, bool cleanable)
    {
        if (!TryComp(grid, out DecalGridComponent? decalGrid))
            return;

        _decals.SetDecalColor(grid, decal, color, decalGrid);
        _decals.SetDecalRotation(grid, decal, angle, decalGrid);
        _decals.SetDecalZIndex(grid, decal, zIndex, decalGrid);
        _decals.SetDecalCleanable(grid, decal, cleanable, decalGrid);
    }
}
