using System.Text.Json;
using AcademyLife.Core;
using Xunit;
using Xunit.Abstractions;

namespace AcademyLife.Tests;

public class ArenaTests(ITestOutputHelper output)
{
    static string Json<T>(T value) => JsonSerializer.Serialize(value, Catalog.Json);
    static BattleRequest Fixture(ulong seed, Strategy own = Strategy.自律) =>
        new(1, true, seed, [[0, 1, 2, 3], [30, 31, 32, 33]], own, Strategy.自律, [0, 30],
            TeamStrategies: [own, Strategy.自律], TeamOrders: [Strategy.自律, Strategy.支援重視]);

    [Fact]
    public void MapsVaryAndAllOpenCellsAreReachable()
    {
        var sample = new ArenaMap(11);
        Assert.NotEqual(sample.Tiles, new ArenaMap(12).Tiles);
        for (ulong seed = 0; seed < 40; seed++)
        {
            var map = new ArenaMap(seed);
            for (int i = 0; i < map.Tiles.Length; i++)
                if (map.Tiles[i] != Tile.Block) Assert.InRange(map.Distance(i, 0), 0, map.Tiles.Length);
        }
    }

    [Fact]
    public void AllPlaybackSpeedsAndSkipResolveTheSameActions()
    {
        var w = Simulation.Enroll(51, "検証生", "その他").World;
        var request = Fixture(51);
        var expected = new ArenaResolver().Resolve(w, request);
        foreach (int batch in new[] { 1, 2, 4, 300 })
        {
            var arena = new Arena(w, request);
            while (!arena.Finished)
            {
                for (int i = 0; i < batch; i++) arena.Step();
                Assert.All(arena.Players, p => Assert.NotEqual(Tile.Block, arena.Map.Tiles[p.Cell]));
            }
            Assert.Equal(Json(expected), Json(arena.Finish()));
            Assert.Same(arena.Finish(), arena.Finish());
            Assert.Equal(arena.Signals.Count(s => s.Action == ArenaAction.攻撃), expected.Performances.Sum(p => p.Attacks));
            Assert.Equal(arena.Signals.Count(s => s.Out), expected.Performances.Sum(p => p.Knockouts));
            Assert.Equal(expected.Performances.Sum(p => p.Received), expected.Performances.Sum(p => p.Damage));
            Assert.Equal(expected.Assists.Count, expected.Performances.Sum(p => p.Supports));
            var teams = arena.Players.GroupBy(p => p.Team).OrderBy(g => g.Key).Select(g => (g.Count(p => p.Hp > 0), g.Sum(p => p.Hp))).ToArray();
            Assert.Equal(teams[0] == teams[1] ? -1 : teams[0].CompareTo(teams[1]) > 0 ? 0 : 1, expected.Winner);
            Assert.True(arena.Tick == Arena.Limit || teams.Any(t => t.Item1 == 0));
            Assert.All(expected.Performances, p => Assert.Equal(0, p.Recovery));
        }
        Assert.Contains(expected.Performances, p => p.Declined > 0);
    }

    [Fact]
    public void AimMobilityAndSupportPolicyChangeObservedPlay()
    {
        var w = Simulation.Enroll(51, "検証生", "その他").World;
        (double Accuracy, int OpeningMoves, int Aids) Sample(int aim, int mobility, Strategy policy)
        {
            int hits = 0, attempts = 0, openingMoves = 0, aids = 0;
            for (ulong seed = 0; seed < 32; seed++)
            {
                for (int i = 0; i < 4; i++) { w.Students[i].Skills[8] = aim; w.Students[i].Skills[10] = mobility; }
                var arena = new Arena(w, Fixture(seed, policy));
                for (int i = 0; i < 15; i++) arena.Step();
                openingMoves += arena.Players.Where(p => p.Team == 0).Sum(p => ArenaMap.Range(p.Cell,
                    (2 + 4 * p.Id) * ArenaMap.Width + 1));
                var stats = arena.Finish().Performances.Where(p => p.Student < 4).ToArray();
                hits += stats.Sum(p => p.Hits); attempts += stats.Sum(p => p.Attacks); aids += stats.Sum(p => p.Supports);
            }
            return ((double)hits / attempts, openingMoves, aids);
        }
        var low = Sample(10, 10, Strategy.攻撃重視);
        var trainedAim = Sample(90, 10, Strategy.攻撃重視);
        var high = Sample(90, 90, Strategy.攻撃重視);
        var support = Sample(90, 90, Strategy.支援重視);
        output.WriteLine($"32 maps: aim {low.Accuracy:P1} / {trainedAim.Accuracy:P1}; opening movement {trainedAim.OpeningMoves} / {high.OpeningMoves}; supports {high.Aids} / {support.Aids}");
        Assert.True(trainedAim.Accuracy > low.Accuracy + .20);
        Assert.True(high.OpeningMoves > trainedAim.OpeningMoves);
        Assert.True(support.Aids > high.Aids);
    }

    [Fact]
    public void TrustAndDisciplineChangeComplianceAtFixedAbility()
    {
        var w = Simulation.Enroll(51, "検証生", "その他").World;
        double Compliance(int trust, int discipline)
        {
            int obeyed = 0, declined = 0;
            for (ulong seed = 0; seed < 20; seed++)
            {
                for (int id = 1; id < 4; id++) { w.Students[id].Discipline = discipline; w.Link(id, 0).Trust = trust; }
                var request = Fixture(seed, Strategy.攻撃重視) with { TeamOrders = [Strategy.支援重視, Strategy.自律] };
                var scores = new ArenaResolver().Resolve(w, request).Performances.Where(p => p.Student is > 0 and < 4);
                foreach (var member in scores) { obeyed += member.Obeyed; declined += member.Declined; }
            }
            return (double)obeyed / (obeyed + declined);
        }
        double initial = Compliance(5, 5), trusted = Compliance(90, 5), disciplined = Compliance(90, 90);
        Assert.True(trusted > initial + .1 && disciplined > trusted + .1);
    }

    [Fact]
    public void MidMatchAndResultSavesResumeWithoutRepeatingAWeekOrRewards()
    {
        var game = Simulation.Enroll(51, "検証生", "その他");
        game.AdvanceWeek();
        while (game.World.Pending != null) game.Answer(1, watchBattle: true);
        Assert.Equal(BattleScreen.Running, game.World.BattleScreen);
        Assert.Equal(Strategy.攻撃重視, game.World.LastStrategy);
        for (int i = 0; i < 19; i++) game.CurrentArena.Step();
        var dir = Directory.CreateTempSubdirectory("academy-arena-");
        try
        {
            var store = new Storage(dir.FullName);
            store.Save(game.World);
            var replay = store.Load();
            Assert.Equal(0, replay.CurrentArena.Tick);
            replay.AdvanceWeek();
            Assert.Empty(replay.World.Battles);
            game.CompleteArena(); replay.CompleteArena();
            Assert.Equal(Json(game.World), Json(replay.World));
            Assert.Equal(0, replay.World.Weeks);
            Assert.Single(replay.World.Battles);
            store.Save(replay.World);
            var result = store.Load();
            result.AdvanceWeek(); result.CompleteArena();
            Assert.Equal(Json(replay.World), Json(result.World));
            game.LeaveBattleResult(); result.LeaveBattleResult(); result.LeaveBattleResult();
            Assert.Equal(Json(game.World), Json(result.World));
            Assert.Equal(1, result.World.Weeks);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void FixturesAndFollowupsUseActualParticipantsAndRecordedActions()
    {
        HashSet<string> seen = [], fixtures = [];
        for (int seed = 42; seed < 142 && (seen.Count < 8 || fixtures.Count < 9); seed++)
        {
            var game = Simulation.Enroll(seed, "検証生", "その他");
            game.SetPolicy(WeeklyPolicy.For(seed % 5));
            var w = game.World;
            while (w.Record == null)
                if (w.Pending != null) game.Answer(0); else game.AdvanceWeek();
            var entrance = w.Battles[0];
            Assert.Equal("入学時の実力測定試合", entrance.Request.Event);
            Assert.InRange(entrance.Request.Week, 1, 2);
            Assert.Contains(entrance.Performances, p => p.Student == w.PlayerId);
            foreach (var b in w.Battles) fixtures.Add(b.Request.Event);
            foreach (var e in w.Diary.Entries.Where(e => e.BattleWeek.HasValue))
            {
                seen.Add(e.Id);
                var b = Assert.Single(w.Battles, b => b.Request.Week == e.BattleWeek);
                Assert.True(b.Request.Week < e.Week);
                var peer = Assert.Single(b.Performances, p => p.Student == e.Peer);
                var own = Assert.Single(b.Performances, p => p.Student == w.PlayerId);
                var team = b.Request.Teams.Single(t => t.Contains(w.PlayerId));
                switch (e.Id)
                {
                    case "bt-aid": Assert.Contains(b.Assists, a => a.From == peer.Student && a.To == w.PlayerId && a.Amount > 0); break;
                    case "bt-visit": Assert.True(peer.Recovery > 0); break;
                    case "bt-meet": Assert.DoesNotContain(peer.Student, team); break;
                    case "bt-rival": Assert.Contains(peer.Student, b.Request.Teams[b.Winner]); break;
                    case "bt-repeat":
                        Assert.Contains(peer.Student, team);
                        Assert.Contains(w.Battles, prior => prior.Request.Week < b.Request.Week && prior.Request.Teams.Any(t => t.Contains(w.PlayerId) && t.Contains(peer.Student))); break;
                    case "bt-nominate": Assert.True(b.Request.Match && own.Points >= b.Performances.Max(p => p.Points)); break;
                    case "bt-admire": Assert.True(peer.Points > own.Points); break;
                    case "bt-invite": Assert.True(own.Points >= 28); break;
                }
            }
        }
        Assert.Equal(9, fixtures.Count);
        Assert.Equal(8, seen.Count);
    }
}
