#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._Starlight.Mapping;
using Content.Client._Starlight.Mapping.UI;
using Content.IntegrationTests.Fixtures;
using Content.Server._Starlight.Mapping;
using Content.Server.Decals;
using Content.Shared.Decals;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Starlight.Mapping;

/// <summary>
/// The mapping editor's right-click menu for tiles and decals. It lists the decals under the cursor: those whose
/// square covers the point, topmost first, including ones whose corner is in a neighbouring decal chunk. Its edits
/// change only what was asked.
/// </summary>
[TestFixture]
[TestOf(typeof(MappingContextMenuEntries))]
public sealed class MappingContextMenuTest : GameTest
{
    private const string DecalId = "Box";

    // Attaches the test player to a viewer entity, so the pair can't be reused as it was.
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task FindsTheDecalsUnderTheCursor()
    {
        var mapSys = SEntMan.System<SharedMapSystem>();
        var decals = SEntMan.System<DecalSystem>();
        var tileDefs = Server.ResolveDependency<ITileDefinitionManager>();
        var playerMan = Server.ResolveDependency<Robust.Server.Player.IPlayerManager>();

        EntityUid gridUid = default;
        uint below = default, above = default, elsewhere = default, acrossChunks = default;

        await Server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId);
            var grid = mapSys.CreateGridEntity(mapId);
            gridUid = grid.Owner;

            var plating = new Tile(tileDefs["Plating"].TileId);
            for (var x = -2; x < 36; x++)
            for (var y = -2; y < 36; y++)
                mapSys.SetTile(grid, grid, new Vector2i(x, y), plating);

            Assert.That(decals.TryAddDecal(DecalId, new EntityCoordinates(gridUid, 1, 1), out below), Is.True);
            Assert.That(decals.TryAddDecal(DecalId, new EntityCoordinates(gridUid, 1, 1), out above, zIndex: 2), Is.True);
            Assert.That(decals.TryAddDecal(DecalId, new EntityCoordinates(gridUid, 5, 5), out elsewhere), Is.True);
            // Its corner is in chunk (0, 0); most of it is in chunk (1, 1).
            Assert.That(decals.TryAddDecal(DecalId, new EntityCoordinates(gridUid, 31.6f, 31.6f), out acrossChunks), Is.True);

            // Something for the client to look through, so it's sent the grid and its decals.
            var viewer = SEntMan.SpawnEntity(null, new EntityCoordinates(gridUid, 16, 16));
            playerMan.SetAttachedEntity(ServerSession!, viewer);
        });

        await RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            var cGrid = CEntMan.GetEntity(SEntMan.GetNetEntity(gridUid));
            var decalGrid = CEntMan.GetComponent<DecalGridComponent>(cGrid);

            uint[] At(float x, float y) =>
                MappingContextMenuEntries.DecalsAt(decalGrid, new Vector2(x, y)).Select(d => d.Id).ToArray();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(At(1.5f, 1.5f), Is.EqualTo(new[] { above, below }), "Two decals on one tile, topmost first.");
                Assert.That(At(5.5f, 5.5f), Is.EqualTo(new[] { elsewhere }));
                Assert.That(At(3.5f, 3.5f), Is.Empty, "No decal covers this tile.");
                Assert.That(At(32.3f, 32.3f), Is.EqualTo(new[] { acrossChunks }), "The decal's corner is in the next chunk.");
            }
        });
    }

    /// <summary>
    /// Editing a tile sets its variant and rotation within what its definition allows, keeps its type, and leaves a
    /// tile that can't turn as it was.
    /// </summary>
    [Test]
    public async Task EditTileKeepsWithinItsDefinition()
    {
        var mapSys = SEntMan.System<SharedMapSystem>();
        var menu = SEntMan.System<MappingContextMenuSystem>();
        var tileDefs = Server.ResolveDependency<ITileDefinitionManager>();

        await Server.WaitAssertion(() =>
        {
            mapSys.CreateMap(out var mapId);
            var grid = mapSys.CreateGridEntity(mapId);
            var slats = (ContentTileDefinition) tileDefs["FloorSteelSlatsContinuous"];
            var plating = (ContentTileDefinition) tileDefs["Plating"];
            Assert.That(slats.AllowRotationMirror && slats.Variants > 2, "The test needs a tile that turns and has variants.");
            Assert.That(plating.AllowRotationMirror, Is.False, "The test needs a tile that doesn't turn.");

            var turning = new Vector2i(0, 0);
            var fixedTile = new Vector2i(1, 0);
            var space = new Vector2i(2, 0);
            mapSys.SetTile(grid, grid, turning, new Tile(slats.TileId));
            mapSys.SetTile(grid, grid, fixedTile, new Tile(plating.TileId));

            Tile TileAt(Vector2i indices) => mapSys.GetTileRef(grid, grid, indices).Tile;

            using (Assert.EnterMultipleScope())
            {
                // Mirrored, turned three quarter turns anticlockwise.
                menu.EditTile(grid, turning, 2, 7);
                Assert.That(TileAt(turning), Is.EqualTo(new Tile(slats.TileId, 0, 2, 7)));

                // A variant past the last becomes the last.
                menu.EditTile(grid, turning, 200, 1);
                Assert.That(TileAt(turning), Is.EqualTo(new Tile(slats.TileId, 0, (byte) (slats.Variants - 1), 1)));

                menu.EditTile(grid, fixedTile, 0, 5);
                Assert.That(TileAt(fixedTile).RotationMirroring, Is.Zero, "A tile that can't turn was turned.");
                Assert.That(TileAt(fixedTile).TypeId, Is.EqualTo(plating.TileId));

                menu.EditTile(grid, space, 0, 1);
                Assert.That(TileAt(space).IsEmpty, Is.True, "Editing space made a tile.");
            }
        });
    }

    /// <summary>The edit windows load, and showing what's being edited doesn't send an edit back.</summary>
    [Test]
    public async Task EditWindowsOpenWithoutSendingAnEdit()
    {
        var tileDefs = Client.ResolveDependency<ITileDefinitionManager>();

        await Client.WaitAssertion(() =>
        {
            var slats = (ContentTileDefinition) tileDefs["FloorSteelSlatsContinuous"];
            var tileWindow = new MappingTileEditWindow("slats", slats, new Tile(slats.TileId, 0, 2, 7));
            var decalWindow = new MappingDecalEditWindow("box",
                new Decal(Vector2.Zero, DecalId, Color.Red, Angle.FromDegrees(90), 3, true));

            var edits = 0;
            tileWindow.OnChanged += (_, _) => edits++;
            decalWindow.OnChanged += (_, _, _, _) => edits++;

            tileWindow.OpenCentered();
            decalWindow.OpenCentered();
            tileWindow.Close();
            decalWindow.Close();

            Assert.That(edits, Is.Zero);
        });
    }

    /// <summary>Editing a decal changes what was asked and keeps its id, prototype and place.</summary>
    [Test]
    public async Task EditDecalKeepsItsIdAndPlace()
    {
        var mapSys = SEntMan.System<SharedMapSystem>();
        var decals = SEntMan.System<DecalSystem>();
        var menu = SEntMan.System<MappingContextMenuSystem>();
        var tileDefs = Server.ResolveDependency<ITileDefinitionManager>();

        await Server.WaitAssertion(() =>
        {
            mapSys.CreateMap(out var mapId);
            var grid = mapSys.CreateGridEntity(mapId);
            mapSys.SetTile(grid, grid, new Vector2i(0, 0), new Tile(tileDefs["Plating"].TileId));

            Assert.That(decals.TryAddDecal(DecalId, new EntityCoordinates(grid, 0, 0), out var id), Is.True);
            var before = decals.GetDecalsInRange(grid, new Vector2(0.5f, 0.5f)).Single(d => d.Index == id).Decal;

            menu.EditDecal(grid, id, Color.Red, Angle.FromDegrees(90), 3, true);

            var after = decals.GetDecalsInRange(grid, new Vector2(0.5f, 0.5f)).Single(d => d.Index == id).Decal;
            using (Assert.EnterMultipleScope())
            {
                Assert.That(after.Color, Is.EqualTo(Color.Red));
                Assert.That(after.Angle.Degrees, Is.EqualTo(90).Within(0.01));
                Assert.That(after.ZIndex, Is.EqualTo(3));
                Assert.That(after.Cleanable, Is.True);
                Assert.That(after.Id, Is.EqualTo(before.Id));
                Assert.That(after.Coordinates, Is.EqualTo(before.Coordinates));
            }

            // No colour draws the decal as its sprite is.
            menu.EditDecal(grid, id, null, Angle.Zero, 0, false);
            var cleared = decals.GetDecalsInRange(grid, new Vector2(0.5f, 0.5f)).Single(d => d.Index == id).Decal;
            Assert.That(cleared.Color, Is.Null);
        });
    }
}
