using System.Text.Json;
using AcademyLife.Core;
using Xunit;

namespace AcademyLife.Tests;

public class SimulationTests
{
    static Simulation Start(int seed) => Simulation.Enroll(seed, "検証生", "その他");
    static void Until(Simulation game, Func<WorldState, bool> condition)
    {
        for (int n = 0; n < 600; n++)
        {
            if (condition(game.World)) return;
            if (game.World.Pending != null) game.Answer(0);
            else game.AdvanceWeek();
        }
        Assert.Fail("進行が停止したか、目的の状態に達しませんでした。");
    }
    static string Snapshot(WorldState w) => JsonSerializer.Serialize(w, Catalog.Json);

    [Fact]
    public void EnrollmentIsDeterministicAndHasTwoCompleteAcademies()
    {
        var w = Start(-42).World;
        Assert.Equal(Snapshot(w), Snapshot(Start(-42).World));
        Assert.Equal("検証生", w.Player.Name);
        Assert.Equal(1, w.Player.Grade);
        Assert.Equal(60, w.Students.Count);
        Assert.Equal(6, w.Students.GroupBy(s => (s.School, s.Grade)).Count());
        Assert.All(w.Active.GroupBy(s => (s.School, s.Grade)), g => Assert.Equal(10, g.Count()));
        Assert.Contains(w.Relations.Values, r => r.From == w.PlayerId);
        Assert.All(w.Active, s => Assert.All(Enumerable.Range(0,16), i => Assert.InRange(s.Skills[i], 1, WeeklyGrowth.Maximum)));
    }

    [Fact]
    public void OnlyValidAllocationsCanChangeTheCarriedPolicy()
    {
        var g = Start(44);
        var policy = WeeklyPolicy.For(2);
        g.SetPolicy(policy);
        Assert.Throws<ArgumentException>(() => g.SetPolicy(new(1, 0, 0, 0, 0)));
        Assert.Throws<ArgumentException>(() => g.SetPolicy(new(-1, 8, 1, 1, 1)));
        g.AdvanceWeek();
        Assert.Equal(policy, g.World.Player.Policy);
    }

    [Fact]
    public void AnnualIntakesPreserveIdsAndAllHistoricalReferences()
    {
        var g = Start(42);
        var w = g.World;
        for (int year = 1; year <= 3; year++)
        {
            Until(g, w => w.Weeks == year * 52);
            Assert.Equal(20 * year, w.Students.Count(t => t.Graduated));
            Assert.Equal(60 + Math.Min(2, year) * 20, w.Students.Count);
            Assert.Equal(Enumerable.Range(0, w.Students.Count), w.Students.Select(s => s.Id));
            Assert.All(w.Students, s => { Assert.NotNull(s.Profile.OriginId); Assert.Equal(3, s.Profile.Memories.Count); });
            if (year < 3) Assert.All(w.Active.GroupBy(s => (s.School, s.Grade)), group => Assert.Equal(10, group.Count()));
            foreach (var r in w.Relations.Values)
            {
                Assert.NotEqual(r.From, r.To);
                Assert.Equal(r.From, w.Students[r.From].Id);
                Assert.Equal(r.To, w.Students[r.To].Id);
            }
            foreach (var s in w.Students.Where(s => s.Partner != null))
                Assert.Equal(s.Id, w.Students[s.Partner!.Value].Partner);
        }
        Assert.True(w.Player.Graduated);
        Assert.NotEmpty(w.Story.Ending);
        Assert.Contains(w.Students, s => s.Id != w.PlayerId && s.Rank >= 2 && s.Wins > 0);
        Assert.Contains(w.Students, s => s.Id != w.PlayerId && s.EverDated);
        var snapshot = Snapshot(w);
        g.AdvanceWeek();
        Assert.Equal(snapshot, Snapshot(w));
    }

    [Theory]
    [InlineData(43, "モブ")]
    [InlineData(99, "友人")]
    [InlineData(42, "主人公")]
    public void StoriesFinishWithExpectedCast(int seed, string role)
    {
        var g = Start(seed);
        Until(g, w => w.Record != null);
        Assert.Equal(role, g.World.Record!.Role);
        Assert.Equal(g.World.Definition.Nodes.Select(n => n.Week), g.World.Story.History.Select(e => e.Week));
        if (role == "友人") { Assert.NotNull(g.World.Story.Hero); Assert.NotEqual(g.World.PlayerId, g.World.Story.Hero); }
    }

    [Theory]
    [InlineData("story")]
    [InlineData("life")]
    [InlineData("strategy")]
    [InlineData("command")]
    [InlineData("boundary")]
    public void SavesAtEveryInterruptionReplayExactly(string phase)
    {
        Simulation? game = null;
        for (int seed = 42; seed < 100 && game == null; seed++)
        {
            var candidate = Start(seed);
            Until(candidate, w => (phase == "boundary" ? w.Weeks == 52 : w.Pending?.Kind == phase) || w.Record != null);
            if (candidate.World.Record == null) game = candidate;
        }
        Assert.NotNull(game);
        if (game.World.Pending != null)
        {
            game.World.Diary.OmitReadings(true);
            var frozen = Snapshot(game.World);
            game.AdvanceWeek();
            Assert.Throws<ArgumentOutOfRangeException>(() => game.Answer(12));
            Assert.Throws<InvalidOperationException>(() => game.SetPolicy(WeeklyPolicy.For(0)));
            Assert.Equal(frozen, Snapshot(game.World));
        }
        string dir = Path.Combine(Path.GetTempPath(), "academy-test-" + Guid.NewGuid());
        try
        {
            var store = new Storage(dir);
            store.Save(game.World);
            var loaded = store.Load();
            Assert.Equal(game.World.Diary.Unread?.Id, loaded.World.Diary.Unread?.Id);
            Assert.Equal(Snapshot(game.World), Snapshot(loaded.World));
            Until(game, w => w.Record != null);
            Until(loaded, w => w.Record != null);
            Assert.Equal(Snapshot(game.World), Snapshot(loaded.World));
            store.Archive(game.World.Record!);
            store.Archive(loaded.World.Record!);
            Assert.Equal(game.World.Record!.Key, Assert.Single(new Storage(dir).Album()).Key);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void BattleResultsRespectTeamAndRecoveryRules()
    {
        var g = Start(51);
        Until(g, w => w.Record != null);
        foreach (var b in g.World.Battles)
        {
            Assert.Equal(2, b.Request.Teams.Length);
            Assert.All(b.Request.Teams, t => Assert.InRange(t.Length, 1, 4));
            Assert.Equal(b.Performances.Count, b.Request.Teams.SelectMany(t => t).Distinct().Count());
            Assert.All(b.Performances, p => Assert.Contains(p.Recovery, b.Request.Match ? new[]{0} : new[]{0,1,3,6}));
        }
        Assert.Contains(g.World.Battles, b => !b.Request.Match && b.Performances.Any(p => p.Recovery > 0));
        var bad = g.World.Battles[0].Request with { Teams = [[1,2,3,4,5], [6]] };
        Assert.Throws<ArgumentException>(() => new ArenaResolver().Resolve(g.World, bad));
    }

    [Fact]
    public void UnobservedResearchNodesStayOutOfTheJournal()
    {
        var g = Start(42);
        var w = g.World;
        Assert.Equal("observatory", w.Story.Id);
        Until(g, w => w.Record != null);
        Assert.DoesNotContain(w.Journal, e => e.Text.Contains("候補") || e.Text.Contains("実験世界"));
        foreach (var node in w.Definition.Nodes)
        {
            if (!w.Journal.Any(e => e.Text.StartsWith(node.Prompt)))
                Assert.DoesNotContain(w.Journal, e => e.Text == node.Notice);
        }
    }

    [Fact]
    public void ForcedRecoveryUsesTheClinicAndLastsThroughTheWeek()
    {
        var g = Start(42);
        var w = g.World;
        Until(g, s => s.Weeks == 4);
        w.Player.Recovery = 1;
        g.SetPolicy(WeeklyPolicy.For(1));
        Until(g, s => s.Weeks == 5);
        Assert.Equal(6, w.Player.Facility);
        Assert.Equal(0, w.Player.Recovery);
        Assert.DoesNotContain(w.Battles.Where(b=>b.Request.Week == 5).SelectMany(b=>b.Request.Teams).SelectMany(t=>t), id=>id == w.PlayerId);
    }

    [Fact]
    public void ResearchCanEndWithoutAnActiveLead()
    {
        var g = Start(52);
        Until(g, w => w.Record != null);
        Assert.Null(g.World.Story.Hero);
        Assert.Equal("観測計画は未解明", g.World.Story.Ending);
        Assert.Equal(156, g.World.Weeks);
    }

    [Fact]
    public void UnknownSaveVersionGivesAnExplicitError()
    {
        var dir = Directory.CreateTempSubdirectory("academy-schema-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "current.json"), """{"schemaVersion":99}""");
            Assert.Throws<InvalidDataException>(() => new Storage(dir.FullName).Load());
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void SkippingFramesAndSteppingWeeksUseTheSameCommands()
    {
        var single = Start(47);
        var batch = Start(47);
        Until(single, w => w.Record != null);
        while (batch.World.Record == null)
        {
            for (int i = 0; i < 4 && batch.World.Pending == null; i++) batch.AdvanceWeek();
            if (batch.World.Pending != null) batch.Answer(0);
        }
        Assert.Equal(Snapshot(single.World), Snapshot(batch.World));
    }
}
