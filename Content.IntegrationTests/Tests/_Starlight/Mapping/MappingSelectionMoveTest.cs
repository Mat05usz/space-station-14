#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server._Starlight.Mapping;
using Content.Shared._Starlight.Mapping;
using Content.Shared.Chemistry.Components;
using Content.Shared.Fluids;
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

            // Puddles delete themselves when unanchored for good.
            var puddles = entMan.System<SharedPuddleSystem>();
            Assert.That(puddles.TrySpillAt(new EntityCoordinates(gridUid, 0.5f, 0.5f), new Solution("Blood", 10), out var puddle), Is.True);
            placed.Add((puddle, new Vector2i(0, 0)));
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

    /// <summary>
    /// The Copy tool: the originals stay as they were, and each copy is at its new tile, anchored if the original was,
    /// with the original's data (here, a name) and seen by the client.
    /// </summary>
    [Test]
    [TestCase(true, 0)]
    [TestCase(true, 1)]
    [TestCase(false, 0)]
    [TestCase(false, 3)]
    public async Task CopyKeepsOriginalsAndCopiesData(bool mapInit, int turns)
    {
        const string wallName = "copied wall";
        var mapSys = SEntMan.System<SharedMapSystem>();
        var xformSys = SEntMan.System<SharedTransformSystem>();
        var metaSys = SEntMan.System<MetaDataSystem>();
        var move = SEntMan.System<MappingSelectionMoveSystem>();
        var tileDefs = Server.ResolveDependency<ITileDefinitionManager>();
        var playerMan = Server.ResolveDependency<Robust.Server.Player.IPlayerManager>();

        var min = new Vector2i(0, 0);
        var max = new Vector2i(2, 2);
        var pivot = new Vector2i(2, 2);
        var offset = new Vector2i(3, 2);

        EntityUid gridUid = default;
        var placed = new List<(EntityUid Uid, string Proto, Vector2i Tile, bool Anchored)>();

        await Server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId, runMapInit: mapInit);
            var grid = mapSys.CreateGridEntity(mapId);
            gridUid = grid.Owner;

            var plating = new Tile(tileDefs["Plating"].TileId);
            for (var x = -Size; x < Size; x++)
            for (var y = -Size; y < Size; y++)
                mapSys.SetTile(grid, grid, new Vector2i(x, y), plating);

            var spawns = new (string Proto, Vector2i Tile, bool Anchored)[]
            {
                (Wall, new Vector2i(1, 1), true),
                (Cable, new Vector2i(2, 1), true),
                (Cable, new Vector2i(2, 0), true),
                ("Crowbar", new Vector2i(0, 0), false),
            };

            foreach (var (proto, tile, anchored) in spawns)
            {
                var uid = SEntMan.SpawnEntity(proto, new EntityCoordinates(gridUid, tile.X + 0.5f, tile.Y + 0.5f));
                var xform = SEntMan.GetComponent<TransformComponent>(uid);
                if (anchored && !xform.Anchored)
                    xformSys.AnchorEntity((uid, xform));

                placed.Add((uid, proto, tile, anchored));
            }

            metaSys.SetEntityName(placed[0].Uid, wallName);

            var viewer = SEntMan.SpawnEntity(null, new EntityCoordinates(gridUid, 2.5f, 2.5f));
            playerMan.SetAttachedEntity(ServerSession!, viewer);
        });

        await RunTicksSync(20);

        var before = new HashSet<EntityUid>();
        await Server.WaitPost(() =>
        {
            var children = SEntMan.GetComponent<TransformComponent>(gridUid).ChildEnumerator;
            while (children.MoveNext(out var child))
                before.Add(child);

            move.CopySelection((gridUid, SEntMan.GetComponent<MapGridComponent>(gridUid)), min, max, offset, pivot, turns);
        });

        await RunTicksSync(20);

        var copies = new List<(NetEntity Net, string Proto)>();
        await Server.WaitAssertion(() =>
        {
            var grid = SEntMan.GetComponent<MapGridComponent>(gridUid);
            using (Assert.EnterMultipleScope())
            {
                foreach (var (uid, proto, tile, anchored) in placed)
                {
                    Assert.That(SEntMan.Deleted(uid), Is.False, $"The original {proto} was deleted.");
                    if (SEntMan.Deleted(uid))
                        continue;

                    var xform = SEntMan.GetComponent<TransformComponent>(uid);
                    Assert.That(mapSys.TileIndicesFor(gridUid, grid, xform.Coordinates), Is.EqualTo(tile), $"The original {proto} moved.");
                    Assert.That(xform.Anchored, Is.EqualTo(anchored), $"The original {proto}'s anchoring changed.");
                    Assert.That(mapSys.GetTileRef(gridUid, grid, tile).Tile.IsEmpty, Is.False, "The original's tile was removed.");

                    var expected = MappingSelectionTransform.Tile(tile, pivot, turns, offset);
                    var copy = FindCopy(gridUid, grid, before, proto, expected);
                    Assert.That(copy, Is.Not.Null, $"No copy of {proto} at {expected}.");
                    if (copy is not { } copyUid)
                        continue;

                    var copyXform = SEntMan.GetComponent<TransformComponent>(copyUid);
                    Assert.That(copyXform.ParentUid, Is.EqualTo(gridUid), $"The copy of {proto} isn't on the grid.");
                    Assert.That(copyXform.Anchored, Is.EqualTo(anchored), $"The copy of {proto} isn't anchored as the original is.");
                    Assert.That(SEntMan.GetComponent<MetaDataComponent>(copyUid).EntityLifeStage,
                        Is.EqualTo(SEntMan.GetComponent<MetaDataComponent>(uid).EntityLifeStage),
                        $"The copy of {proto} isn't initialised as the original is.");
                    if (anchored)
                        Assert.That(mapSys.GetAnchoredEntities(gridUid, grid, expected), Does.Contain(copyUid), $"The copy of {proto} isn't in its snap-grid cell.");

                    copies.Add((SEntMan.GetNetEntity(copyUid), proto));
                }

                var wallCopy = FindCopy(gridUid, grid, before, Wall, MappingSelectionTransform.Tile(placed[0].Tile, pivot, turns, offset));
                if (wallCopy != null)
                    Assert.That(SEntMan.GetComponent<MetaDataComponent>(wallCopy.Value).EntityName, Is.EqualTo(wallName), "The copy didn't keep the original's name.");
            }
        });

        await Client.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var (net, proto) in copies)
                {
                    var uid = CEntMan.GetEntity(net);
                    Assert.That(CEntMan.EntityExists(uid), Is.True, $"Client: the copy of {proto} doesn't exist.");
                }
            }
        });
    }

    /// <summary>A new entity of <paramref name="proto"/> on the grid at <paramref name="tile"/>.</summary>
    private EntityUid? FindCopy(EntityUid gridUid, MapGridComponent grid, HashSet<EntityUid> before, string proto, Vector2i tile)
    {
        var mapSys = SEntMan.System<SharedMapSystem>();
        var children = SEntMan.GetComponent<TransformComponent>(gridUid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (before.Contains(child) ||
                SEntMan.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID != proto ||
                mapSys.TileIndicesFor(gridUid, grid, SEntMan.GetComponent<TransformComponent>(child).Coordinates) != tile)
            {
                continue;
            }

            return child;
        }

        return null;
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
