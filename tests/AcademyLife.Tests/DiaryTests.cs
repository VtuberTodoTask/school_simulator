using System.Text.Json;
using System.Text.Json.Nodes;
using AcademyLife.Core;
using Xunit;

namespace AcademyLife.Tests;

public class DiaryTests
{
    static Simulation Enroll() => Simulation.Enroll(42, "検証生", "その他");

    static void Play(Simulation game, Func<WorldState, bool> stop, int answer = 0)
    {
        for (int i = 0; i < 500 && !stop(game.World); i++)
        {
            Assert.Null(game.World.Record);
            if (game.World.Pending != null) game.Answer(answer);
            else game.AdvanceWeek();
        }
        Assert.True(stop(game.World));
    }

    [Fact]
    public void PublishedCatalogueHasAllTenCategoriesAndScheduledScenes()
    {
        var expected = new Dictionary<string, int> { ["日常"]=33, ["友情"]=21, ["恋愛"]=20, ["対立"]=15,
            ["学業"]=16, ["戦闘"]=29, ["組織"]=21, ["年間行事"]=15, ["学園社会"]=15, ["メインシナリオ"]=30 };
        Assert.Equal(expected.OrderBy(x => x.Key), EventLibrary.All.Values.GroupBy(e => e.Category)
            .ToDictionary(g => g.Key, g => g.Count()).OrderBy(x => x.Key));
        foreach (var scenario in Catalog.Scenarios)
        {
            Assert.Equal(15, scenario.Nodes.Length);
            Assert.Equal(scenario.Nodes.Select(n => n.Week).Distinct().Order(), scenario.Nodes.Select(n => n.Week));
            Assert.All(scenario.Nodes, n => Assert.Equal("story", EventLibrary.All[n.Scene].Source));
        }
    }

    [Fact]
    public void BranchRemembersTheAnswerAndUsesTheSameActor()
    {
        var g = Simulation.Enroll(43, "検証生", "その他");
        Play(g, w => w.Pending?.Kind == "life" && w.Diary.Entries[w.Diary.Awaiting!.Value].Id == "chalk");
        var state = JsonSerializer.Serialize(g.World, Catalog.Json);
        var alternate = new Simulation(JsonSerializer.Deserialize<WorldState>(state, Catalog.Json)!);
        g.Answer(0);
        alternate.Answer(1);
        Play(g, w => w.Record != null);
        Play(alternate, w => w.Record != null);
        var diary = g.World.Diary;
        var original = Assert.Single(diary.Entries, e => e.Id == "chalk");
        var later = Assert.Single(diary.Entries, e => e.Id == "carbon");
        Assert.NotNull(original.Peer);
        Assert.Equal(original.Peer, later.Peer);
        Assert.True(later.Week > original.Week);
        Assert.Contains(original.Title, later.Past);
        Assert.DoesNotContain(alternate.World.Diary.Entries, e => e.Id == "carbon");
        Assert.NotEqual(g.World.Record!.Key, alternate.World.Record!.Key);
    }

    [Fact]
    public void FastReadStopsAtImportantEventsAndSkipStopsAtChoices()
    {
        var g = Enroll();
        var d = g.World.Diary;
        d.OmitReadings(false);
        Assert.Equal("door", d.Unread!.Id);
        Play(g, w => w.Diary.Awaiting.HasValue);
        d.OmitReadings(true);
        Assert.Equal(d.Awaiting, d.ReadCount);
        int pos = d.ReadCount;
        var e = d.Unread!;
        d.MarkRead();
        g.AdvanceWeek();
        Assert.Same(e, d.Unread);
        Assert.Equal(pos, d.ReadCount);
        g.Answer(0);
        Assert.NotEmpty(e.Result);
        Assert.Equal(pos, d.ReadCount);
        d.MarkRead();
        Assert.Equal(pos + 1, d.ReadCount);
    }

    [Fact]
    public void VisibleNewsAndAlbumRespectADeclinedInvitation()
    {
        var g = Enroll();
        Play(g, w => w.Record != null, 1);
        var entries = g.World.Diary.Entries;
        Assert.Contains(entries, e => e.Id == "o15");
        Assert.DoesNotContain(entries, e => e.Id is "o06" or "o08" or "o11" or "o13" or "o14");
        var memories = g.World.Record!.Memories!;
        Assert.All(memories, e => Assert.Contains(e, entries));
        Assert.Equal(3, memories.GroupBy(e => Math.Max(0, e.Week - 1) / 52).Count());
    }

    [Fact]
    public void ObservationsUseCommittedBattleAndMembershipFacts()
    {
        var g = Enroll();
        Play(g, w => w.Record != null);
        var w = g.World;
        var appearances = w.Battles.Where(b => b.Performances.Any(p => p.Student == w.PlayerId)).ToArray();
        Assert.Equal(appearances.Length, w.Diary.Entries.Count(e => e.Id is "score-win" or "score-loss" or "score-draw"));
        Assert.Equal(appearances.Count(b => b.Performances.Any(p => p.Student == w.PlayerId && p.Recovery > 0)),
            w.Diary.Entries.Count(e => e.Id == "infirmary"));
        Assert.Equal(w.MembershipHistory.Count(m => m.Student == w.PlayerId && m.Rank > 0), w.Diary.Entries.Count(e => e.Id == "promotion"));
        Assert.All(EventLibrary.All.Values.Where(e => e.Source == "fact"), e => { Assert.Null(e.Effect); Assert.Null(e.Options); });
    }

    [Fact]
    public void VersionOnePendingStoryResumesAtTheOldDecision()
    {
        var game = Simulation.Enroll(54, "検証生", "その他");
        Play(game, w => w.Pending?.Kind == "story");
        var json = JsonSerializer.SerializeToNode(game.World, Catalog.Json)!.AsObject();
        json.Remove("diary");
        json["schemaVersion"] = 1;
        json["story"]!["stage"] = 0;
        json["story"]!["history"] = new JsonArray();
        var dir = Directory.CreateTempSubdirectory("academy-v1-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "current.json"), json.ToJsonString());
            var g = new Storage(dir.FullName).Load();
            Assert.Equal("invite", g.World.Definition.Nodes[g.World.Story.Stage].Kind);
            g.Answer(0);
            Play(g, w => w.Record != null);
            Assert.Equal(156, g.World.Weeks);
            Assert.Contains(g.World.Diary.Entries, e => e.Id == "o15");
        }
        finally { dir.Delete(true); }
    }
}
