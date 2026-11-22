#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server._Starlight.Mapping;
using Content.Shared._Starlight.Mapping;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Starlight.Mapping;

/// <summary>
/// The mapping editor's Select tool: moving (and turning) a rectangle of a grid keeps its entities, anchored where
/// they should be.
/// </summary>
[TestFixture]
[TestOf(typeof(MappingSelectionMoveSystem))]
public sealed class MappingSelectionMoveTest : GameTest
{
    private static readonly EntProtoId Wall = "WallSolid";
    private static readonly EntProtoId Cable = "CableHV";

    private const int Size = 8;

    // Attaches the test player to a viewer entity, so the pair can't be reused as it was.
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public async Task MovedEntitiesSurviveAndAnchor(int turns)
    {
        var entMan = Server.EntMan;
        var mapSys = entMan.System<SharedMapSystem>();
        var xformSys = entMan.System<SharedTransformSystem>();
        var move = entMan.System<MappingSelectionMoveSystem>();
        var tileDefs = Server.ResolveDependency<ITileDefinitionManager>();

        var testMap = await Pair.CreateTestMap();
        EntityUid gridUid = default;
        var placed = new List<(EntityUid Uid, Vector2i Tile)>();

        var min = new Vector2i(0, 0);
        var max = new Vector2i(2, 2);
        var pivot = new Vector2i(2, 2);
        var offset = new Vector2i(3, 2);

        await Server.WaitPost(() =>
        {
            var grid = mapSys.CreateGridEntity(testMap.MapId);
            gridUid = grid.Owner;

            var plating = new Tile(tileDefs["Plating"].TileId);
            for (var x = -Size; x < Size; x++)
            for (var y = -Size; y < Size; y++)
                mapSys.SetTile(grid, grid, new Vector2i(x, y), plating);

            foreach (var (proto, tile) in new[] { (Wall, new Vector2i(1, 1)), (Cable, new Vector2i(2, 1)), (Cable, new Vector2i(2, 0)) })
            {
                var uid = entMan.SpawnEntity(proto, new EntityCoordinates(gridUid, tile.X + 0.5f, tile.Y + 0.5f));
                var xform = entMan.GetComponent<TransformComponent>(uid);
                if (!xform.Anchored)
                    xformSys.AnchorEntity((uid, xform));

                placed.Add((uid, tile));
            }
        });

        await Server.WaitRunTicks(5);

        await Server.WaitPost(() =>
        {
            var grid = entMan.GetComponent<MapGridComponent>(gridUid);
            move.MoveSelection((gridUid, grid), min, max, offset, pivot, turns);
        });

        await Server.WaitRunTicks(5);

        await Server.WaitAssertion(() =>
        {
            var grid = entMan.GetComponent<MapGridComponent>(gridUid);
            using (Assert.EnterMultipleScope())
            {
                foreach (var (uid, tile) in placed)
                {
                    Assert.That(entMan.Deleted(uid), Is.False, $"{entMan.ToPrettyString(uid)} was deleted by the move.");
                    if (entMan.Deleted(uid))
                        continue;

                    var xform = entMan.GetComponent<TransformComponent>(uid);
                    var expected = MappingSelectionTransform.Tile(tile, pivot, turns, offset);
                    Assert.That(xform.ParentUid, Is.EqualTo(gridUid), $"{entMan.ToPrettyString(uid)} left the grid.");
                    Assert.That(xform.Anchored, Is.True, $"{entMan.ToPrettyString(uid)} isn't anchored after the move.");
                    Assert.That(mapSys.TileIndicesFor(gridUid, grid, xform.Coordinates), Is.EqualTo(expected),
                        $"{entMan.ToPrettyString(uid)} isn't on the tile it should have moved to.");
                }
            }
        });
    }

    /// <summary>
    /// What a connected client sees after a move: every moved entity at its new tile, in the client's sprite tree
    /// there and not at its old tile. Also checks the server's lookup, which collision uses. Run on a map that has
    /// been initialised and on one that hasn't, as the mapping command loads maps.
    /// </summary>
    [Test]
    [TestCase(true, 0)]
    [TestCase(true, 1)]
    [TestCase(false, 0)]
    [TestCase(false, 1)]
    public async Task ClientSeesMovedEntities(bool mapInit, int turns)
    {
        var mapSys = SEntMan.System<SharedMapSystem>();
        var xformSys = SEntMan.System<SharedTransformSystem>();
        var lookup = SEntMan.System<EntityLookupSystem>();
        var move = SEntMan.System<MappingSelectionMoveSystem>();
        var tileDefs = Server.ResolveDependency<ITileDefinitionManager>();
        var playerMan = Server.ResolveDependency<Robust.Server.Player.IPlayerManager>();

        var min = new Vector2i(0, 0);
        var max = new Vector2i(2, 2);
        var pivot = new Vector2i(2, 2);
        var offset = new Vector2i(3, 2);

        EntityUid gridUid = default;
        MapId mapId = default;
        var placed = new List<(NetEntity Net, string Proto, Vector2i Tile)>();

        await Server.WaitPost(() =>
        {
            mapSys.CreateMap(out mapId, runMapInit: mapInit);
            var grid = mapSys.CreateGridEntity(mapId);
            gridUid = grid.Owner;

            var plating = new Tile(tileDefs["Plating"].TileId);
            for (var x = -Size; x < Size; x++)
            for (var y = -Size; y < Size; y++)
                mapSys.SetTile(grid, grid, new Vector2i(x, y), plating);

            var spawns = new (string Proto, Vector2i Tile)[]
            {
                ("Autolathe", new Vector2i(0, 2)),
                ("ComputerPowerMonitoring", new Vector2i(1, 2)),
                ("AirlockGlass", new Vector2i(0, 1)),
                (Wall, new Vector2i(1, 1)),
                (Cable, new Vector2i(2, 1)),
            };

            foreach (var (proto, tile) in spawns)
            {
                var uid = SEntMan.SpawnEntity(proto, new EntityCoordinates(gridUid, tile.X + 0.5f, tile.Y + 0.5f));
                var xform = SEntMan.GetComponent<TransformComponent>(uid);
                if (!xform.Anchored)
                    xformSys.AnchorEntity((uid, xform));

                placed.Add((SEntMan.GetNetEntity(uid), proto, tile));
            }

            // Something for the client to look through, so PVS sends it the grid.
            var viewer = SEntMan.SpawnEntity(null, new EntityCoordinates(gridUid, 2.5f, 2.5f));
            playerMan.SetAttachedEntity(ServerSession!, viewer);
        });

        await RunTicksSync(20);

        await Server.WaitPost(() =>
        {
            move.MoveSelection((gridUid, SEntMan.GetComponent<MapGridComponent>(gridUid)), min, max, offset, pivot, turns);
        });

        await RunTicksSync(20);

        await Server.WaitAssertion(() =>
        {
            var grid = SEntMan.GetComponent<MapGridComponent>(gridUid);
            using (Assert.EnterMultipleScope())
            {
                foreach (var (net, proto, tile) in placed)
                {
                    var uid = SEntMan.GetEntity(net);
                    Assert.That(SEntMan.Deleted(uid), Is.False, $"Server: {proto} was deleted.");
                    if (SEntMan.Deleted(uid))
                        continue;

                    var expected = MappingSelectionTransform.Tile(tile, pivot, turns, offset);
                    var xform = SEntMan.GetComponent<TransformComponent>(uid);
                    Assert.That(mapSys.TileIndicesFor(gridUid, grid, xform.Coordinates), Is.EqualTo(expected), $"Server: {proto} on the wrong tile.");
                    Assert.That(xform.Anchored, Is.True, $"Server: {proto} isn't anchored.");
                    Assert.That(mapSys.GetAnchoredEntities(gridUid, grid, expected), Does.Contain(uid), $"Server: {proto} isn't in its new snap-grid cell.");
                    Assert.That(mapSys.GetAnchoredEntities(gridUid, grid, tile), Does.Not.Contain(uid), $"Server: {proto} is still in its old snap-grid cell.");
                    Assert.That(lookup.GetLocalEntitiesIntersecting(gridUid, expected), Does.Contain(uid), $"Server: lookup doesn't find {proto} at its new tile.");
                    Assert.That(lookup.GetLocalEntitiesIntersecting(gridUid, tile), Does.Not.Contain(uid), $"Server: lookup still finds {proto} at its old tile.");
                }
            }
        });

        await Client.WaitAssertion(() =>
        {
            var cMapSys = CEntMan.System<SharedMapSystem>();
            var cXform = CEntMan.System<SharedTransformSystem>();
            var spriteTree = CEntMan.System<Robust.Client.ComponentTrees.SpriteTreeSystem>();
            var cGrid = CEntMan.GetEntity(SEntMan.GetNetEntity(gridUid));
            var cGridComp = CEntMan.GetComponent<MapGridComponent>(cGrid);

            using (Assert.EnterMultipleScope())
            {
                foreach (var (net, proto, tile) in placed)
                {
                    var uid = CEntMan.GetEntity(net);
                    Assert.That(CEntMan.EntityExists(uid), Is.True, $"Client: {proto} doesn't exist.");
                    if (!CEntMan.EntityExists(uid))
                        continue;

                    var expected = MappingSelectionTransform.Tile(tile, pivot, turns, offset);
                    var xform = CEntMan.GetComponent<TransformComponent>(uid);
                    Assert.That(cMapSys.TileIndicesFor(cGrid, cGridComp, xform.Coordinates), Is.EqualTo(expected), $"Client: {proto} on the wrong tile.");
                    Assert.That(xform.Anchored, Is.True, $"Client: {proto} isn't anchored.");

                    if (!CEntMan.TryGetComponent(uid, out Robust.Client.GameObjects.SpriteComponent? sprite))
                        continue;

                    Assert.That(sprite.Visible, Is.True, $"Client: {proto}'s sprite is hidden.");
                    var newCentre = cMapSys.GridTileToWorldPos(cGrid, cGridComp, expected);
                    var oldCentre = cMapSys.GridTileToWorldPos(cGrid, cGridComp, tile);
                    var found = new HashSet<Entity<Robust.Client.GameObjects.SpriteComponent, TransformComponent>>();
                    spriteTree.QueryAabb(found, mapId, Box2.CenteredAround(newCentre, new System.Numerics.Vector2(0.2f)));
                    Assert.That(found.Any(e => e.Owner == uid), Is.True, $"Client: {proto} isn't in the sprite tree at its new tile.");
                    found.Clear();
                    spriteTree.QueryAabb(found, mapId, Box2.CenteredAround(oldCentre, new System.Numerics.Vector2(0.2f)));
                    Assert.That(found.Any(e => e.Owner == uid), Is.False, $"Client: {proto} is still in the sprite tree at its old tile.");
                    Assert.That(cXform.GetMapId(uid), Is.EqualTo(mapId));
                }
            }
        });
    }

    [Test]
    public void QuarterTurnIsClockwise()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MappingSelectionTransform.Rotate(new Vector2i(0, 1), 1), Is.EqualTo(new Vector2i(1, 0)),
                "A quarter turn should take north to east.");
            Assert.That(MappingSelectionTransform.Tile(new Vector2i(1, 1), new Vector2i(2, 2), 1, new Vector2i(3, 2)),
                Is.EqualTo(new Vector2i(4, 5)));
        }
    }
}
