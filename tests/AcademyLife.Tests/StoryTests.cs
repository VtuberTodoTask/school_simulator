using System.Text.Json;
using AcademyLife.Core;
using Xunit;

namespace AcademyLife.Tests;

public sealed class StoryTests
{
    static string Json(object model) => JsonSerializer.Serialize(model, Catalog.Json);
    internal static Campaign Start(int seed = 99, int focus = 1)
    {
        var game = Campaign.Birth(seed, "検証生", "その他");
        game.SetFocus(focus);
        return game;
    }

    internal static void Play(Campaign game, Func<bool>? stop = null, bool read = false, string route = "field")
    {
        var state = game.State;
        for (int i = 0; i < 1000; i++)
        {
            if (stop?.Invoke() == true) return;
            if (state.CurrentStory != null)
            {
                if (read) game.NextLine(true);
                else game.SkipEvent();
            }
            else if (state.Phase == LifePhase.エピローグ) break;
            else if (state.ChildhoodChoice != null) game.Recall(0);
            else if (game.World.StagedBattle != null) game.FinishBattle();
            else if (state.Deciding) game.Intervene(route);
            else game.Advance();
        }
        Assert.Null(stop);
        Assert.Equal(LifePhase.エピローグ, state.Phase);
        Assert.Null(state.CurrentStory);
    }

    [Fact]
    public void SameSimulationUnderEveryReadingSpeedAndReplay()
    {
        var read = Start();
        var skip = Start();
        Play(read, read: true);
        Play(skip);
        Assert.NotEmpty(read.State.ReadKeys);
        Assert.Empty(skip.State.ReadKeys);
        Assert.Equal(Json(read.Album()), Json(skip.Album()));
        Assert.Equal(Json(read.World), Json(skip.World));
        Assert.Equal(Json(read.State.Growth), Json(skip.State.Growth));
        Assert.Equal(read.State.Moments, skip.State.Moments);
        var before = Json(skip.State);
        var record = skip.Album();
        Assert.Contains(record.Stories, e => e.Context.Id == "epilogue" && e.Scenes.Length > 5);
        Assert.All(record.Stories.Where(e => e.Context.Choices.Length > 0), e =>
        {
            Assert.Contains(e.Context.Choices, o => o.Enabled && o.Id == e.Context.Answer);
            Assert.NotEmpty(e.Context.Result);
        });
        Assert.Equal(before, Json(skip.State));
    }

    [Fact]
    public void ResumeInQueueAndAtUnresolvedFieldActionDoesNotRepeatEffects()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CampaignStore(root.FullName);
            var c = Start();
            Play(c, () => c.State.CurrentStory?.Context.Id == "coup.outbreak");
            c.NextLine(true);
            var before = Json(c.State);
            c.Advance();
            Assert.Throws<InvalidOperationException>(() => c.Intervene("field"));
            Assert.Equal(before, Json(c.State));
            Assert.True(c.State.Stories.Count > c.State.StoryIndex + 1);
            store.Save(c);
            var loaded = store.Load();
            Assert.Equal(before, Json(loaded.State));
            while (loaded.State.CurrentStory != null) loaded.SkipEvent();
            Assert.True(loaded.State.Deciding);
            loaded.Intervene("field");
            Assert.Throws<InvalidOperationException>(() => loaded.FinishBattle());
            Assert.Equal("field", loaded.State.Stories.Single(e => e.Context.Id == "coup.decision").Context.Answer);
            Assert.Empty(loaded.State.Stories.Single(e => e.Context.Id == "coup.decision").Context.Result);
            store.Save(loaded);
            var mid = store.Load();
            Assert.Equal(Json(loaded.State), Json(mid.State));
            Play(mid);
            Play(c);
            Assert.Equal(Json(c.Album()), Json(mid.Album()));
            Assert.Equal(3, mid.Growth.FieldBattles);
            Assert.Equal(3, mid.State.Stories.Count(e => e.Context.Id == "coup.result"));
            store.Save(mid);
            store.Save(store.Load());
            Assert.Single(store.Albums());
            Assert.Equal(Json(mid.Album()), Json(store.Albums().Single()));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void SkipsDoNotMarkUnreadTextOrAnswerQuestions()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CampaignStore(root.FullName);
            var first = Start();
            Play(first, () => first.State.CurrentStory?.Context.Id == "childhood.choice");
            var lines = first.State.CurrentStory!.Scenes;
            first.NextLine(true);
            first.SkipEvent();
            store.Save(first);
            Assert.Equal(lines[0].ReadKey, Assert.Single(store.ReadKeys()));
            var second = Start();
            second.State.ReadKeys.UnionWith(store.ReadKeys());
            Play(second, () => second.State.CurrentStory?.Context.Id == "childhood.choice");
            second.SkipSeen();
            Assert.Single(lines);
            Assert.Null(second.State.CurrentStory);
            Assert.NotNull(second.State.ChildhoodChoice);
            var before = Json(second.State);
            second.Advance();
            second.SkipSeen();
            Assert.Equal(before, Json(second.State));
            first.Recall(0);
            second.Recall(1);
            Assert.NotEqual(first.State.CurrentStory!.Scenes[0].ReadKey, second.State.CurrentStory!.Scenes[0].ReadKey);
            Assert.Throws<InvalidOperationException>(() => second.Recall(1));
            Play(first, () => first.State.CurrentStory?.Context.Id == "coup.intro");
            Play(second, () => second.State.CurrentStory?.Context.Id == "coup.intro");
            first.NextLine(true);
            second.State.ReadKeys.UnionWith(first.State.ReadKeys);
            second.SkipSeen();
            Assert.Equal(1, second.State.SceneIndex);
            Assert.DoesNotContain(second.State.CurrentStory!.Scenes[1].ReadKey, second.State.ReadKeys);
        }
        finally { root.Delete(true); }
    }

    [Theory]
    [InlineData(99, 1, "field", "友人")]
    [InlineData(33, 2, "evidence", "主人公")]
    [InlineData(43, 4, "observe", "モブ")]
    public void ViewpointAndChoicesFollowPublicEvents(int seed, int focus, string route, string role)
    {
        var c = Start(seed, focus);
        Play(c, route: route);
        var stories = c.State.Stories;
        var intro = stories.Single(e => e.Context.Id == "coup.intro").Context;
        Assert.Equal("生徒会", intro.Cast["council"].Organization);
        Assert.Equal("風紀委員会", intro.Cast["discipline"].Organization);
        Assert.DoesNotContain("hero", intro.Cast.Keys);
        Assert.Equal("未定", intro.Values["role"]);
        var decision = stories.First(e => e.Context.Id == "coup.decision");
        Assert.Equal(role, decision.Context.Values["role"]);
        Assert.Equal(6, decision.Context.Choices.Length);
        Assert.Equal(route, decision.Context.Answer);
        Assert.Equal(3, stories.Count(e => e.Context.Id == "coup.result"));
        Assert.Equal(route == "field" ? 3 : 0, stories.Count(e => e.Context.Id == "coup.field"));
        Assert.All(stories, e =>
        {
            Assert.All(e.Scenes, line =>
            {
                Assert.DoesNotContain("{", line.Text);
                Assert.True(line.Speaker == "" || e.Context.Cast.ContainsKey(line.Speaker));
            });
            Assert.All(e.Context.Bonds, b => Assert.True(b.From == c.Player.Id || b.To == c.Player.Id));
            if (e.Context.Values["stage"] != "3") Assert.DoesNotContain("ending", e.Context.Values.Keys);
            if (e.Context.Phase != LifePhase.エピローグ) Assert.DoesNotContain("personal", e.Context.Values.Keys);
        });
    }

    [Fact]
    public void AvertedIncidentNeverInventsParticipantsOrDecisions()
    {
        var game = Start(1, 3);
        Play(game);
        var stories = game.State.Stories;
        Assert.Contains(stories, e => e.Context.Id == "coup.prevented");
        Assert.DoesNotContain(stories, e => e.Context.Id is "coup.outbreak" or "coup.decision" or "coup.result");
        Assert.DoesNotContain(stories, e => e.Context.Cast.ContainsKey("hero"));
        Assert.Contains(stories, e => e.Context.Id == "coup.after");
    }

    sealed class Probe : IEventTextProvider
    {
        public StoryLine[] Render(StoryContext c)
        {
            var lines = new FixedEventTextProvider(StoryBook.Default).Render(c);
            c.Values.Clear();
            c.Cast.Clear();
            Array.Clear(c.Choices);
            return lines;
        }
    }

    [Fact]
    public void ProviderCannotWriteThroughToTheRecordAndTheRecordDoesNotTrackLiveState()
    {
        var baseline = Start();
        var c = new Campaign(Start().State) { TextProvider = new Probe() };
        Play(c);
        Play(baseline);
        Assert.Equal(Json(baseline.Album()), Json(c.Album()));
        var first = c.State.Stories[0].Context;
        Assert.Equal("未発覚", first.Values["gift"]);
        Assert.Empty(first.Values["giftId"]);
        Assert.DoesNotContain("tension", first.Values.Keys);
        var frozen = Json(c.State.Stories);
        c.Player.Name = "別名";
        c.Player.Skills[0] = 0;
        c.World.Relations.Clear();
        c.Growth.Arts.Clear();
        Assert.Equal(frozen, Json(c.State.Stories));
    }

    [Fact]
    public void ScriptErrorsAreDetectedBeforePlayback()
    {
        StoryDefinition d = new("test", "見出し", "日常", 1, "寮", "概要", ["player"], [new("a", "文")]);
        foreach (var line in new SceneDefinition[]
        {
            new("a", "{privateSeed}"), new("a", "{player"), new("a", "文", "peer"),
            new("a", "文", When: ["unknown>=5"]), new("a", "文", When: ["trust>=五"]),
            new("a", "文", When: ["role=新入生"]), new("a", "文", When: ["skill:unknown>=1"]),
            new("a", "文", When: ["career=unknown"]), new("a", "文", When: ["stance=新入生"]),
            new("a", "文", When: ["past:missing=true"]), new("a", "文", When: ["stage==1"])
        }) Assert.Throws<InvalidDataException>(() => new StoryBook([d with { Scenes = [line] }]));
        Assert.Throws<InvalidDataException>(() => new StoryBook([d, d]));
        Assert.Throws<InvalidDataException>(() => new StoryBook([d with { Requires = "test" }]));
        Assert.Throws<InvalidDataException>(() => new StoryBook([d with { Choices = ["field"] }]));
        Assert.Throws<JsonException>(() => StoryBook.Parse("""[{"typo":1}]"""));
    }

    [Fact]
    public void LegacySlotIsReadOnlyAndReopensThePendingDecision()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var c = Start();
            Play(c, () => c.State.ChildhoodChoice != null);
            c.State.Stories.Clear();
            c.State.StoryIndex = 0;
            c.State.Version = 7;
            c.State.Highlights.Add(new(1, "思い出", "あの日の記録"));
            var path = Path.Combine(root.CreateSubdirectory("v07").FullName, "current.json");
            var original = Json(c.State);
            File.WriteAllText(path, original);
            var store = new CampaignStore(root.FullName);
            var resumed = store.Load();
            Assert.Equal("legacy", resumed.State.CurrentStory!.Context.Id);
            resumed.SkipEvent();
            Assert.Equal("childhood.choice", resumed.State.CurrentStory!.Context.Id);
            Assert.Equal(9, resumed.State.Version);
            store.Save(resumed);
            Assert.Equal(original, File.ReadAllText(path));
            Assert.Equal(Json(resumed.State), Json(store.Load().State));
        }
        finally { root.Delete(true); }
    }
}

