using System.Text.Json;
using AcademyLife.Core;
using Xunit;
using Xunit.Abstractions;

namespace AcademyLife.Tests;

public sealed class ArenaMovementTests(ITestOutputHelper output)
{
    static WorldState Fixture(int seed, int size)
    {
        var world = Simulation.Enroll(seed, "試験生", "その他").World;
        world.PlayerId = 0;
        if (seed == 70)
            foreach (var person in world.Students)
            {
                person.Skills[13] = 0;
                person.Skills[10] = 90;
            }
        foreach (int start in new[] { 0, 30 })
            for (int a = start; a < start + size; a++)
                for (int b = start; b < start + size; b++)
                    if (a != b) world.Link(a, b).Trust = 30;
        return world;
    }

    static BattleRequest Request(ulong seed, int size, Strategy blue, Strategy red) =>
        new(0, true, seed, [Enumerable.Range(0, size).ToArray(), Enumerable.Range(30, size).ToArray()],
            Strategy.自律, Strategy.自律, [0, 30], TeamStrategies: [blue, red], TeamOrders: [Strategy.自律, Strategy.自律]);

    // Independently check the observed path, without relying on the AI's detector.
    static bool ThreeLaps(List<int> path)
    {
        for (int length = 2; length <= 6 && path.Count >= 3 * length + 1; length += 2)
        {
            int i = 1;
            while (i <= 2 * length + 1 && path[^i] == path[^(i + length)]) i++;
            if (i > 2 * length + 1) return true;
        }
        return false;
    }

    [Theory]
    [InlineData(0, Strategy.自律, Strategy.自律, 32)] // v0.8 cells 251 ↔ 252 at the edge of the center
    [InlineData(18, Strategy.生存重視, Strategy.攻撃重視, 1)] // cells 152 ↔ 153 for the rest of the match
    [InlineData(1, Strategy.生存重視, Strategy.生存重視, 0)] // cells 58 ↔ 59 with no tags or aid
    public void FormerlyStuckPlayerParticipates(int map, Strategy blue, Strategy red, int id)
    {
        var arena = new Arena(Fixture(17, 4), Request((ulong)map, 4, blue, red));
        var player = arena.Players.Single(p => p.Id == id);
        bool startedSearch = false;
        while (!arena.Finished)
        {
            arena.Step();
            if (player.Objective == ArenaObjective.相手を探す) startedSearch = true;
            if (startedSearch) Assert.NotEqual(ArenaObjective.中央に集合, player.Objective);
            if (player.MoveTick != arena.Tick) continue;
            Assert.Contains(player.Cell, arena.Map.Neighbors(player.Previous));
            Assert.True(player.Destination.HasValue);
            Assert.Equal(player.Cell, player.RecentCells[^1]);
        }
        Assert.Contains(arena.Signals, s => s.From == id);
    }

    [Fact]
    public void ReplayingTicksRestoresRouteHistoryAndActions()
    {
        var world = Fixture(17, 4);
        var request = Request(19, 4, Strategy.自律, Strategy.自律);
        var arena = new Arena(world, request);
        while (!arena.Finished && arena.Players.All(p => p.Loops.Count == 0)) arena.Step();
        var redirect = arena.Players.SelectMany(p => p.Loops).First();
        Assert.NotEqual(redirect.Rejected, redirect.Redirected);
        var restored = new Arena(world, request);
        for (int i = 0; i < arena.Tick; i++) restored.Step();
        static string Trace(Arena a) => JsonSerializer.Serialize(a.Players.Select(p => new
        {
            p.Id, p.Objective, p.Destination, p.GoalTick, p.TargetId, p.Reason, p.RecentCells, p.NoProgressTicks, p.Loops
        }));
        Assert.Equal(Trace(arena), Trace(restored));
        var result = arena.Finish();
        while (!restored.Finished)
            for (int n = 0; n < 6; n++) restored.Step();
        Assert.Equal(Trace(arena), Trace(restored));
        Assert.Equal(arena.Signals, restored.Signals);
        Assert.Equal(JsonSerializer.Serialize(result), JsonSerializer.Serialize(restored.Finish()));
        Assert.Equal(JsonSerializer.Serialize(result), JsonSerializer.Serialize(new ArenaResolver().Resolve(world, request)));
    }

    [Fact]
    public void BlockedCellCannotServeAsARouteDestination()
    {
        var map = new ArenaMap(11);
        int obstacle = Array.IndexOf(map.Tiles, Tile.Block);
        Assert.Equal(int.MaxValue, map.Distance(0, obstacle));
        Assert.Equal(int.MaxValue, map.Distance(obstacle, 0));
    }

    [Fact]
    public void ShortRoutesDoNotRepeatAcrossMapsAndPolicies()
    {
        int games = 0, players = 0, inactive = 0, repeats = 0, redirects = 0, timedOut = 0;
        int retreats = 0, cover = 0, aid = 0, waiting = 0;
        foreach (var (seed, size) in new[] { (17, 4), (51, 1), (70, 3) })
        {
            var world = Fixture(seed, size);
            foreach (var blue in Enum.GetValues<Strategy>())
                foreach (var red in Enum.GetValues<Strategy>())
                    for (ulong map = 0; map < 40; map++)
                    {
                        var arena = new Arena(world, Request(map, size, blue, red));
                        var paths = arena.Players.ToDictionary(p => p.Id, p => new List<int> { p.Cell });
                        HashSet<int> repeated = [];
                        while (!arena.Finished)
                        {
                            arena.Step();
                            foreach (var p in arena.Players)
                            {
                                var path = paths[p.Id];
                                if (p.Action is ArenaAction.攻撃 or ArenaAction.支援 or ArenaAction.待機)
                                {
                                    if (p.Action == ArenaAction.待機) waiting++;
                                    if (path.Count > 1) { path.Clear(); path.Add(p.Cell); }
                                }
                                else if (p.MoveTick == arena.Tick)
                                {
                                    if (p.Action == ArenaAction.後退) retreats++;
                                    if (p.Action == ArenaAction.遮蔽) cover++;
                                    path.Add(p.Cell);
                                    if (ThreeLaps(path)) repeated.Add(p.Id);
                                }
                            }
                        }
                        games++;
                        players += arena.Players.Count;
                        repeats += repeated.Count;
                        redirects += arena.Players.Sum(p => p.Loops.Count);
                        if (arena.Tick == Arena.Limit) timedOut++;
                        foreach (var row in arena.Finish().Performances)
                        {
                            aid += row.Supports;
                            if (row.Attacks + row.Supports == 0 && row.Survival >= 20) inactive++;
                        }
                    }
        }
        output.WriteLine($"試合 {games}　延べ人数 {players}　3周反復 {repeats}　20秒以上で攻撃・支援なし {inactive}");
        output.WriteLine($"再選択 {redirects}　時間切れ {timedOut}　後退 {retreats}　遮蔽 {cover}　支援 {aid}　待機中の延べtick {waiting}");
        Assert.Equal(0, repeats);
        Assert.Equal(0, inactive);
        Assert.True(redirects > 0 && retreats > 0 && cover > 0 && aid > 0 && waiting > 0);
    }
}
