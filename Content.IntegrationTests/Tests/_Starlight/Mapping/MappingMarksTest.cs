#nullable enable
using System.IO;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server._Starlight.Mapping;
using Content.Shared._Starlight.Mapping;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Starlight.Mapping;

/// <summary>
/// The mapping editor's marks: they're put down, cut and removed by tile, reach the client, survive saving and grid
/// merges, and never ship in a map.
/// </summary>
[TestFixture]
[TestOf(typeof(MappingMarksSystem))]
public sealed class MappingMarksTest : GameTest
{
    // Attaches the test player to a viewer entity, so the pair can't be reused as it was.
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    /// <summary>
    /// Removing at a tile removes only the marks over it, and the last one takes the component with it, so a map
    /// without marks saves as it did before.
    /// </summary>
    [Test]
    public async Task RemovesOnlyTheMarksOverTheTile()
    {
        var mapSys = SEntMan.System<SharedMapSystem>();
        var marks = SEntMan.System<MappingMarksSystem>();

        await Server.WaitAssertion(() =>
        {
            mapSys.CreateMap(out var mapId);
            var grid = mapSys.CreateGridEntity(mapId).Owner;

            marks.AddMark(grid, new MappingMark(new Vector2i(0, 0), new Vector2i(2, 2), MappingMarkKind.Boring));
            // Corners given the other way round still cover the same tiles.
            marks.AddMark(grid, new MappingMark(new Vector2i(6, 6), new Vector2i(4, 4), MappingMarkKind.Boring));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(marks.RemoveMarksAt(grid, new Vector2i(3, 3)), Is.Zero, "No mark covers this tile.");
                Assert.That(marks.RemoveMarksAt(grid, new Vector2i(2, 0)), Is.EqualTo(1), "The tile is a corner of the first mark.");
                Assert.That(SEntMan.GetComponent<MappingMarksComponent>(grid).Marks, Has.Count.EqualTo(1));
                Assert.That(marks.RemoveMarksAt(grid, new Vector2i(5, 5)), Is.EqualTo(1));
                Assert.That(SEntMan.HasComponent<MappingMarksComponent>(grid), Is.False,
                    "A grid with no marks left keeps the component.");
            }
        });
    }

    /// <summary>
    /// Cutting a tile takes it out of every mark over it and leaves the rest of each mark. Removing whole doesn't work
    /// through a cut tile, and a mark with every tile cut is removed.
    /// </summary>
    [Test]
    public async Task CutsOneTileAndRemovesAnEmptyMark()
    {
        var mapSys = SEntMan.System<SharedMapSystem>();
        var marks = SEntMan.System<MappingMarksSystem>();

        await Server.WaitAssertion(() =>
        {
            mapSys.CreateMap(out var mapId);
            var grid = mapSys.CreateGridEntity(mapId).Owner;

            marks.AddMark(grid, new MappingMark(new Vector2i(0, 0), new Vector2i(2, 0), MappingMarkKind.Boring));
            marks.AddMark(grid, new MappingMark(new Vector2i(1, 0), new Vector2i(1, 1), MappingMarkKind.Boring));
            var comp = SEntMan.GetComponent<MappingMarksComponent>(grid);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(marks.CutMarksAt(grid, new Vector2i(1, 0)), Is.EqualTo(2), "Both marks cover the tile.");
                Assert.That(comp.Marks.Any(mark => mark.Contains(new Vector2i(1, 0))), Is.False, "The tile is still marked.");
                Assert.That(comp.Marks[0].Contains(new Vector2i(0, 0)) && comp.Marks[0].Contains(new Vector2i(2, 0)),
                    Is.True, "Cutting one tile took others with it.");
                Assert.That(marks.CutMarksAt(grid, new Vector2i(1, 0)), Is.Zero, "The tile was already cut.");
                Assert.That(marks.RemoveMarksAt(grid, new Vector2i(1, 0)), Is.Zero, "Removed a mark through a cut tile.");

                Assert.That(marks.CutMarksAt(grid, new Vector2i(1, 1)), Is.EqualTo(1));
                Assert.That(comp.Marks, Has.Count.EqualTo(1), "The second mark has no tiles left but wasn't removed.");

                Assert.That(marks.CutMarksAt(grid, new Vector2i(0, 0)), Is.EqualTo(1));
                Assert.That(marks.CutMarksAt(grid, new Vector2i(2, 0)), Is.EqualTo(1));
                Assert.That(SEntMan.HasComponent<MappingMarksComponent>(grid), Is.False,
                    "A grid with no marks left keeps the component.");
            }
        });
    }

    /// <summary>The client is sent a grid's marks, so the editor can draw them.</summary>
    [Test]
    public async Task ClientSeesMarks()
    {
        var mapSys = SEntMan.System<SharedMapSystem>();
        var marks = SEntMan.System<MappingMarksSystem>();
        var tileDefs = Server.ResolveDependency<ITileDefinitionManager>();
        var playerMan = Server.ResolveDependency<Robust.Server.Player.IPlayerManager>();

        EntityUid gridUid = default;
        await Server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId);
            var grid = mapSys.CreateGridEntity(mapId);
            gridUid = grid.Owner;

            var plating = new Tile(tileDefs["Plating"].TileId);
            for (var x = 0; x < 8; x++)
            for (var y = 0; y < 8; y++)
                mapSys.SetTile(grid, grid, new Vector2i(x, y), plating);

            marks.AddMark(gridUid, new MappingMark(new Vector2i(1, 2), new Vector2i(3, 5), MappingMarkKind.Boring));
            marks.CutMarksAt(gridUid, new Vector2i(2, 3));

            // Something for the client to look through, so it's sent the grid.
            var viewer = SEntMan.SpawnEntity(null, new EntityCoordinates(gridUid, 4, 4));
            playerMan.SetAttachedEntity(ServerSession!, viewer);
        });

        await RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            var cGrid = CEntMan.GetEntity(SEntMan.GetNetEntity(gridUid));
            Assert.That(CEntMan.TryGetComponent(cGrid, out MappingMarksComponent? cMarks), Is.True,
                "The client wasn't sent the grid's marks.");

            var mark = cMarks!.Marks.Single();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(mark.Min, Is.EqualTo(new Vector2i(1, 2)));
                Assert.That(mark.Max, Is.EqualTo(new Vector2i(3, 5)));
                Assert.That(mark.Kind, Is.EqualTo(MappingMarkKind.Boring));
                Assert.That(mark.Holes, Is.EquivalentTo(new[] { new Vector2i(2, 3) }));
            }
        });
    }

    /// <summary>Marks are saved with the grid and come back when it's loaded, as autosaves need.</summary>
    [Test]
    public async Task MarksSurviveSaveAndLoad()
    {
        var mapSys = SEntMan.System<SharedMapSystem>();
        var marks = SEntMan.System<MappingMarksSystem>();
        var loader = SEntMan.System<MapLoaderSystem>();
        var tileDefs = Server.ResolveDependency<ITileDefinitionManager>();

        await Server.WaitAssertion(() =>
        {
            mapSys.CreateMap(out var mapId);
            var grid = mapSys.CreateGridEntity(mapId);
            mapSys.SetTile(grid, grid, Vector2i.Zero, new Tile(tileDefs["Plating"].TileId));
            marks.AddMark(grid, new MappingMark(new Vector2i(-3, 1), new Vector2i(2, 7), MappingMarkKind.Boring));
            marks.CutMarksAt(grid, new Vector2i(-1, 4));

            var writer = new StringWriter();
            Assert.That(loader.TrySaveGrid(grid, writer), Is.True);
            var saved = writer.ToString();
            Assert.That(saved, Does.Contain("type: MappingMarks"));

            mapSys.CreateMap(out var otherMap);
            Assert.That(loader.TryLoadGrid(otherMap, new StringReader(saved), "marks", out var loaded), Is.True);

            var mark = SEntMan.GetComponent<MappingMarksComponent>(loaded!.Value).Marks.Single();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(mark.Min, Is.EqualTo(new Vector2i(-3, 1)));
                Assert.That(mark.Max, Is.EqualTo(new Vector2i(2, 7)));
                Assert.That(mark.Kind, Is.EqualTo(MappingMarkKind.Boring));
                Assert.That(mark.Holes, Is.EquivalentTo(new[] { new Vector2i(-1, 4) }));
            }
        });
    }

    /// <summary>
    /// When <c>mergetouching</c> absorbs a grid, its marks move to the grid it's merged into, at the same place in
    /// the world. Its cables come along too, rather than being cut.
    /// </summary>
    [Test]
    public async Task MergeKeepsTheAbsorbedGridsMarks()
    {
        var mapSys = SEntMan.System<SharedMapSystem>();
        var xformSys = SEntMan.System<SharedTransformSystem>();
        var marks = SEntMan.System<MappingMarksSystem>();
        var merge = SEntMan.System<MappingGridMergeSystem>();
        var tileDefs = Server.ResolveDependency<ITileDefinitionManager>();

        EntityUid big = default;
        EntityUid small = default;
        EntityUid cable = default;
        await Server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId);
            var plating = new Tile(tileDefs["Plating"].TileId);

            // Tiles x 0 to 3; the small grid's tiles start at x 4, so they touch.
            var bigGrid = mapSys.CreateGridEntity(mapId);
            big = bigGrid.Owner;
            for (var x = 0; x < 4; x++)
            for (var y = 0; y < 2; y++)
                mapSys.SetTile(bigGrid, bigGrid, new Vector2i(x, y), plating);

            var smallGrid = mapSys.CreateGridEntity(mapId);
            small = smallGrid.Owner;
            xformSys.SetWorldPosition(small, new System.Numerics.Vector2(4, 0));
            for (var x = 0; x < 2; x++)
            for (var y = 0; y < 2; y++)
                mapSys.SetTile(smallGrid, smallGrid, new Vector2i(x, y), plating);

            marks.AddMark(big, new MappingMark(new Vector2i(0, 0), new Vector2i(1, 1), MappingMarkKind.Boring));
            marks.AddMark(small, new MappingMark(new Vector2i(0, 0), new Vector2i(1, 1), MappingMarkKind.Boring));
            marks.CutMarksAt(small, new Vector2i(1, 1));

            cable = SEntMan.SpawnEntity("CableHV", new EntityCoordinates(small, 0.5f, 0.5f));
            Assert.That(SEntMan.GetComponent<TransformComponent>(cable).Anchored, Is.True);
        });

        await Server.WaitRunTicks(5);

        await Server.WaitAssertion(() =>
        {
            var (kept, merged) = merge.MergeTouching(big);
            Assert.That(merged, Is.EqualTo(1));
            Assert.That(kept, Is.EqualTo(big), "The grid with more tiles is kept.");

            var keptMarks = SEntMan.GetComponent<MappingMarksComponent>(big).Marks
                .Select(mark => (mark.Min, mark.Max))
                .ToArray();
            Assert.That(keptMarks, Is.EquivalentTo(new[]
            {
                (new Vector2i(0, 0), new Vector2i(1, 1)),
                (new Vector2i(4, 0), new Vector2i(5, 1)),
            }));

            var moved = SEntMan.GetComponent<MappingMarksComponent>(big).Marks.Single(mark => mark.Min == new Vector2i(4, 0));
            Assert.That(moved.Holes, Is.EquivalentTo(new[] { new Vector2i(5, 1) }), "The cut tile didn't move with the mark.");
        });

        // A cut cable is only deleted at the end of the tick.
        await Server.WaitRunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(cable), Is.False, "The merge cut the cable.");
            var xform = SEntMan.GetComponent<TransformComponent>(cable);
            Assert.That(xform.ParentUid, Is.EqualTo(big));
            Assert.That(xform.Anchored, Is.True);
        });
    }

    /// <summary>Marks are only for the mapper's own use, so no shipped map may contain them.</summary>
    [Test]
    public async Task NoShippedMapHasMarks()
    {
        var resources = Server.ResolveDependency<IResourceManager>();

        await Server.WaitAssertion(() =>
        {
            var withMarks = resources.ContentFindFiles(new ResPath("/Maps/"))
                .Where(path => path.Extension == "yml")
                .Where(path => resources.ContentFileReadAllText(path).Contains("type: MappingMarks"))
                .Select(path => path.ToString())
                .ToList();

            Assert.That(withMarks, Is.Empty,
                "These maps still have mapping editor marks. Remove them with the Mark tool or the clearmappingmarks command.");
        });
    }
}
