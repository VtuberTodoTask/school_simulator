using AcademyLife.Core;
using Xunit;
using System.Text.Json;

namespace AcademyLife.Tests;

public class CampaignTests
{
    static void Step(Campaign c, string route = "observe")
    {
        if (c.State.ChildhoodChoice != null) c.Recall(0);
        else if (c.World.StagedBattle != null) c.FinishBattle();
        else if (c.State.Deciding) c.Intervene(Coup.Definition.Routes.Any(r => r.Id == route && c.Available(r)) ? route : "observe");
        else c.Advance();
    }
    static void Until(Campaign c, Func<bool> stop, string route = "observe")
    {
        for (int i = 0; i < 120; i++)
        {
            while (c.State.CurrentStory != null) c.SkipEvent();
            if (stop()) break;
            Step(c, route);
        }
        Assert.True(stop());
    }

    static Campaign AtCrisis(int seed, int focus, bool forced = true)
    {
        var game = Campaign.Birth(seed, "検証生", "その他", forced, forced ? [Coup.Definition.Id] : []);
        game.SetFocus(focus);
        Until(game, () => game.State.Phase == LifePhase.重大シナリオ);
        if (game.World.StagedBattle != null) game.FinishBattle();
        while (game.State.CurrentStory != null) game.SkipEvent();
        return game;
    }

    [Fact]
    public void IdenticalBirthsLeadToDistinctInterventionsAndCareers()
    {
        var field = Coup.Definition.Routes.Single(r => r.Id == "field");
        var evidence = Coup.Definition.Routes.Single(r => r.Id == "evidence");
        var combat = AtCrisis(43, field.Focus);
        var knowledge = AtCrisis(43, evidence.Focus);
        Assert.Equal(combat.Player.Talent, knowledge.Player.Talent);
        Assert.Equal(combat.Growth.GiftId, knowledge.Growth.GiftId);
        Assert.Equal(combat.Player.Profile.OriginId, knowledge.Player.Profile.OriginId);
        Assert.True(combat.Player.Skills[field.Stat] > knowledge.Player.Skills[field.Stat]);
        Assert.True(knowledge.Player.Skills[evidence.Stat] > combat.Player.Skills[evidence.Stat]);
        Assert.True(combat.Available(field));
        Assert.True(knowledge.Available(evidence));
        combat.Intervene(field.Id);
        while (combat.State.CurrentStory != null) combat.SkipEvent();
        Assert.False(combat.World.StagedBattle!.Match);
        var expected = combat.CurrentArena().Finish();
        combat.FinishBattle();
        Assert.Equal(expected.Winner, combat.World.Battles[^1].Winner);
        Assert.Equal(expected.Performances, combat.World.Battles[^1].Performances);
        knowledge.Intervene(evidence.Id);
        Assert.Null(knowledge.World.StagedBattle);
        Assert.True(knowledge.State.Evidence > 0);
        Until(combat, () => combat.State.Phase == LifePhase.エピローグ, field.Id);
        Until(knowledge, () => knowledge.State.Phase == LifePhase.エピローグ, evidence.Id);
        Assert.Equal(combat.Growth.FieldBattles, combat.State.Interventions.Count(i => i.Route == field.Id));
        Assert.All(knowledge.World.Battles, result => Assert.True(result.Request.Match));
        Assert.NotEqual(combat.Album().PersonalEnding, knowledge.Album().PersonalEnding);
        Assert.All(knowledge.Growth.Arts.Values, rank => Assert.InRange(rank, 1, 5));
        Assert.Contains(5, knowledge.Growth.Arts.Values);
    }

    [Fact]
    public void FirstEncounterUnlocksAnOtherwisePreventedIncidentAcrossRuns()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CampaignStore(root.FullName);
            var candidates = Enumerable.Range(1, 50).Select(seed => AtCrisis(seed, 0, false));
            var prevented = candidates.First(c => !c.State.Encountered);
            store.Save(prevented);
            Assert.Empty(store.Encounters());
            var encountered = candidates.First(c => c.State.Encountered);
            store.Save(encountered);
            var reopened = new CampaignStore(root.FullName);
            Assert.Contains(Coup.Definition.Id, reopened.Encounters());
            Assert.All(encountered.State.Achievements, title => Assert.Contains(title, reopened.Achievements()));
            var replay = Campaign.Birth(prevented.World.Seed, "検証生", "その他", true, reopened.Encounters());
            Assert.Empty(replay.Growth.Arts);
            Assert.Null(replay.State.Buddy);
            Assert.False(replay.State.Encountered);
            Assert.DoesNotContain(replay.State.News, n => n.Text.Contains(Coup.Definition.Name));
            Until(replay, () => replay.State.Deciding);
            Assert.True(replay.State.Encountered);
            Assert.Equal(prevented.World.InitialSkills, replay.World.InitialSkills);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void PendingChoicesPauseTheClockAndSurviveReload()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CampaignStore(root.FullName);
            var game = Campaign.Birth(13, "生徒", "その他", true, [Coup.Definition.Id]);
            game.SetFocus(4);
            Until(game, () => game.State.ChildhoodChoice != null);
            store.Save(game);
            var resumed = store.Load();
            Assert.Equal(game.State.ChildhoodChoice, resumed.State.ChildhoodChoice);
            resumed.Advance();
            Assert.Equal(game.State.Period, resumed.State.Period);
            game.Recall(1);
            resumed.Recall(1);
            Until(game, () => game.State.Deciding);
            Until(resumed, () => resumed.State.Deciding);
            store.Save(resumed);
            resumed = store.Load();
            Assert.True(resumed.State.Deciding);
            resumed.Advance();
            Assert.Equal(game.World.Random.State, resumed.World.Random.State);
            Assert.Equal(game.State.Period, resumed.State.Period);
            Until(game, () => game.State.Phase == LifePhase.エピローグ, "accord");
            Until(resumed, () => resumed.State.Phase == LifePhase.エピローグ, "accord");
            Assert.Equal(JsonSerializer.Serialize(game.Album()), JsonSerializer.Serialize(resumed.Album()));
            Assert.Equal(game.State.Moments, resumed.State.Moments);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void GiftAndLearnedArtBothIncreaseArenaHpWithoutChangingBaseStats()
    {
        var game = Enumerable.Range(0, 150).Select(seed => Campaign.Birth(seed, "生徒", "その他"))
            .First(c => c.Growth.Gift.Effect == "arena:1");
        game.SetFocus(0);
        Until(game, () => game.World.StagedBattle != null && game.Growth.Arts.ContainsKey("stamina"));
        var before = game.Player.Skills.ToArray();
        var baseline = new Arena(game.World, game.World.StagedBattle!);
        var modified = game.CurrentArena().Players.Single(p => p.Id == game.Player.Id);
        var stamina = Curriculum.ByArt["stamina"];
        double art = stamina.Values[game.Growth.Arts[stamina.Id] - 1];
        double gift = game.Growth.Gift.Values[game.Growth.Rank - 1];
        Assert.Equal(before[1] + gift + art, modified.Person.Skills[1], 8);
        Assert.True(modified.MaxHp > baseline.Players.Single(p => p.Id == game.Player.Id).MaxHp);
        game.FinishBattle();
        Assert.Equal(before, game.Player.Skills);
        Assert.All(game.World.Battles.SelectMany(b => b.Performances), p => Assert.Equal(0, p.Recovery));
    }

    [Fact]
    public void SocialTrainingFormsAMutualBondAndBringsThatPeerIntoTheArena()
    {
        var game = Enumerable.Range(1, 20).Select(seed => AtCrisis(seed, 4)).First(c => c.State.Buddy.HasValue);
        int buddy = game.State.Buddy!.Value;
        int player = game.Player.Id;
        Assert.True(game.World.FindRelation(player, buddy)!.Trust > 0);
        Assert.True(game.World.FindRelation(buddy, player)!.Trust > 0);
        var shared = game.State.Moments.Where(m => m.From == player && m.To == buddy || m.From == buddy && m.To == player);
        Assert.True(shared.Select(m => m.Period).Distinct().Count() >= 2);
        Assert.True(game.World.Relations.Values.Count(r => r.From == player) > 1);
        Until(game, () => game.World.StagedBattle != null);
        Assert.Contains(buddy, game.World.StagedBattle!.Teams[0]);
        var competitor = game.CurrentArena().Players.Single(p => p.Id == player);
        Assert.True(competitor.Person.Skills[12] > game.Player.Skills[12]);
    }
    [Fact]
    public void EventRequirementGrantsAllEligibleRanksDuringTheOmenPeriod()
    {
        var game = Campaign.Birth(28, "生徒", "その他");
        var command = Curriculum.ByArt["command"];
        game.SetFocus(3);
        Until(game, () => game.World.Weeks == Curriculum.Rules.OmenPeriod - 1);
        if (game.World.StagedBattle != null) game.FinishBattle();
        while (game.State.CurrentStory != null) game.SkipEvent();
        Assert.False(game.Growth.Arts.ContainsKey(command.Id));
        game.Advance();
        Assert.Contains("omen", game.Growth.Events);
        int eligible = Enumerable.Range(0, 5).Count(rank =>
            command.Conditions.All(c => game.Read(game.Player, c.Key) >= c.Targets[rank]));
        Assert.True(eligible > 0);
        Assert.Equal(eligible, game.Growth.Arts.GetValueOrDefault(command.Id));
    }

    [Fact]
    public void BirthDiscoveryAndAcquisitionUseDistinctRules()
    {
        var c = Campaign.Birth(47, "生徒", "その他");
        Assert.All(c.State.Growth, d => Assert.Contains(d.Gift, Curriculum.Gifts));
        Assert.False(c.Growth.Revealed);
        c.SetFocus(2);
        c.Player.Skills[0] = 51;
        Until(c, () => c.Growth.Practice[2] == 2);
        Assert.True(c.Growth.Arts["analysis"] >= 1);
        Until(c, () => c.State.Phase == LifePhase.学園育成);
        Assert.True(c.Growth.Revealed);
        Assert.Single(c.Player.Profile.Memories);
        Assert.Single(c.State.Checkpoints);
        Assert.Equal(c.Player.Skills, c.World.InitialSkills);
        c.Growth.Rank = 1;
        foreach (var req in c.Growth.Gift.Conditions.Where(x => x.Key.StartsWith("stat:")))
            c.Player.Skills[int.Parse(req.Key[5..])] = 0;
        Array.Clear(c.Growth.Practice);
        double before = c.Probability(c.Player);
        Array.Fill(c.Growth.Practice, 20);
        Assert.True(c.Probability(c.Player) > before);
        c.Growth.Rank = 3;
        Assert.Equal(0, c.Probability(c.Player));
    }
    [Fact]
    public void ArenaResumePreservesResultsAndLegacySlot()
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var old = Path.Combine(root, "current.json");
            File.WriteAllText(old, "legacy");
            var storage = new CampaignStore(root);
            var c = Campaign.Birth(17, "生徒", "その他");
            c.SetFocus(1);
            Until(c, () => c.World.StagedBattle != null);
            var baseStats = c.Player.Skills.ToArray();
            for (int i = 0; i < 22; i++) c.StepArena();
            storage.Save(c);
            var resumed = storage.Load();
            Assert.Equal(22, resumed.CurrentArena().Tick);
            Assert.Equal(baseStats, c.Player.Skills);
            Until(c, () => c.State.Phase == LifePhase.エピローグ);
            Until(resumed, () => resumed.State.Phase == LifePhase.エピローグ);
            Assert.Equal(JsonSerializer.Serialize(c.Album()), JsonSerializer.Serialize(resumed.Album()));
            storage.Save(c);
            storage.Save(resumed);
            Assert.Single(storage.Albums());
            Assert.Equal("legacy", File.ReadAllText(old));
        }
        finally { Directory.Delete(root, true); }
    }
    [Fact]
    public void LowAptitudeCanOvertakeAHigherStartAndRareBonusesCanExceedTheBaseCap()
    {
        var social = Campaign.Birth(97, "検証生", "その他");
        var control = Campaign.Birth(10, "検証生", "その他");
        Assert.True(social.Player.Skills[4] < control.Player.Skills[4]);
        Assert.True(social.Player.Talent[4] < control.Player.Talent[4]);
        social.SetFocus(4);
        control.SetFocus(1);
        Until(social, () => social.State.Phase == LifePhase.エピローグ, "accord");
        Until(control, () => control.State.Phase == LifePhase.エピローグ, "field");
        Assert.True(social.Player.Skills[4] > control.Player.Skills[4]);
        Assert.Contains(social.State.Interventions, act => act.Route == "accord");

        var rare = Campaign.Birth(53, "検証生", "その他");
        rare.SetFocus(1);
        Until(rare, () => rare.World.StagedBattle is { Week: 20 });
        var arena = rare.CurrentArena();
        var entrant = arena.Players.Single(p => p.Id == rare.Player.Id);
        Assert.Equal("reflex", rare.Growth.GiftId);
        Assert.Equal(3, rare.Growth.Rank);
        Assert.True(entrant.Person.Skills[9] > WeeklyGrowth.Maximum);
        Assert.Equal(rare.Player.Skills[9] + rare.Growth.Bonus("arena:9"), entrant.Person.Skills[9], 8);
        Assert.True(rare.Player.Skills[9] <= WeeklyGrowth.Maximum);
    }

    [Fact]
    public void CrisisAdvancesWithAnAbsentBuddyAndNoPlayerIntervention()
    {
        Assert.Throws<ArgumentException>(() => Campaign.Birth(1, "生徒", "その他", true));
        var c = Campaign.Birth(1, "生徒", "その他", true, [Coup.Definition.Id]);
        Until(c, () => c.State.Deciding);
        c.State.Buddy = null;
        Until(c, () => c.State.Phase == LifePhase.エピローグ);
        Assert.True(c.State.Encountered);
        Assert.All(c.State.Interventions, r => Assert.Equal("observe", r.Route));
        Assert.Equal(3, c.State.Checkpoints.Count);
        Assert.NotEmpty(c.Album().WorldEnding);
        Assert.Null(c.Album().Buddy);
    }
}
