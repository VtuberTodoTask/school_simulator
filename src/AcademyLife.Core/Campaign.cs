using System.Text.Json.Serialization;

namespace AcademyLife.Core;

public enum LifePhase { 出生, 学園育成, 重大シナリオ, エピローグ }
public record FocusDefinition(string Name, int[] Stats);
public record DiscoveryRules(int FirstPeriod, int PracticeRequired, int AssessmentPeriod, int SchoolDecisionPeriod,
    string[] Activities, string[] OrganizationDescriptions);
public record CampaignRules(int BirthPeriods, int EntryAge, int YearPeriods, int SchoolPeriods, int OmenPeriod,
    int CrisisPeriod, int MatchInterval, double FocusGrowth, double OtherGrowth, double ChildGrowth, FocusDefinition[] Focuses);
public record Requirement(string Key, double[] Targets);
public record Art(string Id, string Name, string Effect, double[] Values, Requirement[] Conditions);
public record Gift(string Id, string Name, string Rarity, int Weight, string Description, string Reveal,
    string Effect, double[] Values, Requirement[] Conditions, double[][] Chance, string[] RankEvents);
public static class Curriculum
{
    public static readonly CampaignRules Rules = Catalog.Read<CampaignRules>("campaign");
    public static readonly DiscoveryRules Discovery = Catalog.Read<DiscoveryRules>("discovery");
    public static readonly Gift[] Gifts = Catalog.Read<Gift[]>("supernatural");
    public static readonly Art[] Arts = Catalog.Read<Art[]>("skills");
    public static readonly Dictionary<string, Art> ByArt = Arts.ToDictionary(x => x.Id);
    public static readonly Dictionary<string, Gift> ByGift = Gifts.ToDictionary(x => x.Id);
    public static readonly string[] Ranks = ["", "I", "II", "III", "IV", "V"];
    public static string EffectAmount(string key, double value) =>
        key.StartsWith("growth:") ? value.ToString("0.#%") : value.ToString("0.##");
    public static string EffectName(string key) => key.Split(':') switch
    {
        ["arena", var stat] => "競技の" + Catalog.Campus.Skills[int.Parse(stat)],
        ["growth", var focus] => Rules.Focuses[int.Parse(focus)].Name + "成長率",
        ["trust"] => "信頼",
        ["calm"] => "救護・調停",
        ["accord"] => "交渉",
        ["evidence"] => "調査",
        _ => throw new InvalidDataException(key)
    };
}

public sealed class Development
{
    public required string GiftId { get; init; }
    public int Rank { get; set; } = 1;
    public bool Revealed { get; set; }
    public int Focus { get; set; }
    public int[] Practice { get; init; } = new int[5];
    public Dictionary<string, int> Arts { get; init; } = [];
    public HashSet<string> Events { get; init; } = [];
    public int Matches { get; set; }
    public int FieldBattles { get; set; }
    [JsonIgnore] public Gift Gift => Curriculum.ByGift[GiftId];
    public IEnumerable<(string Name, string Effect, double Value)> Modifiers()
    {
        if (Revealed) yield return (Gift.Name, Gift.Effect, Gift.Values[Rank - 1]);
        foreach (var (id, rank) in Arts)
        {
            var art = Curriculum.ByArt[id];
            yield return (art.Name, art.Effect, art.Values[rank - 1]);
        }
    }
    public double Bonus(string key) => Modifiers().Where(m => m.Effect == key).Sum(m => m.Value);
}

public record FocusChange(int Period, int Focus);
public record Milestone(int Period, string Title, string Body);
public record PhaseStats(LifePhase Phase, int Period, double[] Stats);
public sealed partial class CampaignState
{
    public int Version { get; set; } = 9;
    public required WorldState World { get; init; }
    public List<Development> Growth { get; init; } = [];
    public LifePhase Phase { get; set; }
    public int Childhood { get; set; }
    public int RevealAt { get; set; }
    public int MemoryAt { get; set; }
    public string? ChildhoodChoice { get; set; }
    public List<Milestone> Highlights { get; init; } = [];
    public List<LogEntry> News { get; init; } = [];
    public List<FocusChange> FocusHistory { get; init; } = [];
    public List<PhaseStats> Checkpoints { get; init; } = [];
    public double[] BirthStats { get; init; } = [];
    public double[] Delta { get; set; } = new double[16];
    public List<string> RecentArts { get; init; } = [];
    public int Goals { get; set; }
    public HashSet<string> Achievements { get; init; } = [];
    [JsonIgnore] public int Period => Childhood + World.Weeks;
    [JsonIgnore] public Development PlayerGrowth => Growth[World.PlayerId];
}

public sealed partial class Campaign(CampaignState state)
{
    public CampaignState State { get; } = state;
    public WorldState World => State.World;
    public Student Player => World.Player;
    public Development Growth => State.PlayerGrowth;
    static CampaignRules Rules => Curriculum.Rules;
    RandomStream R => World.Random;
    public static Campaign Birth(int seed, string name, string gender, bool force = false, IEnumerable<string>? encountered = null)
    {
        if (string.IsNullOrWhiteSpace(name) || !Catalog.Campus.Genders.Contains(gender)) throw new ArgumentException("氏名と性別を確認してください。");
        var rng = new RandomStream { State = unchecked((ulong)(long)seed) };
        var w = new WorldState { SchemaVersion = 7, Seed = seed, Random = rng, Story = new() { Id = Coup.Definition.Id } };
        var generator = new Simulation(w);
        generator.AddClass(rng.Index(Catalog.Campus.Academies.Length), 1);
        w.PlayerId = rng.Index(w.Students.Count);
        w.Player.Name = name.Trim();
        w.Player.Gender = gender;
        var game = new Campaign(new()
        {
            World = w,
            BirthStats = [.. w.Player.Skills],
            RevealAt = 1 + rng.Index(Rules.BirthPeriods - 1),
            MemoryAt = 1 + rng.Index(Rules.BirthPeriods - 1)
        });
        foreach (var s in w.Students)
        {
            var gift = Curriculum.Gifts[rng.Weighted(Curriculum.Gifts.Select(g => g.Weight).ToArray())];
            game.State.Growth.Add(new() { GiftId = gift.Id, Focus = s.Id == w.PlayerId ? 0 : rng.Index(5) });
            s.Organization = 0;
        }
        // Keep the opening cast legible even if two generated students share a name.
        var names = new HashSet<string> { w.Player.Name };
        var academy = Catalog.Campus.Academies[w.Player.School];
        foreach (var npc in w.Students.Where(s => s.Id != w.PlayerId))
        {
            if (!names.Add(npc.Name))
                npc.Name = academy.Family.SelectMany(f => academy.Given.Select(g => f + " " + g)).First(names.Add);
        }
        game.State.FocusHistory.Add(new(0, game.Growth.Focus));
        game.RollIncident(force, encountered);
        game.Log(w.Player.Name + "が生まれた。");
        game.Narrate("birth");
        return game;
    }
    public void SetFocus(int focus)
    {
        if ((uint)focus >= Rules.Focuses.Length) throw new ArgumentOutOfRangeException(nameof(focus));
        if (State.Phase == LifePhase.エピローグ || Growth.Focus == focus) return;
        Growth.Focus = focus;
        if (State.FocusHistory[^1].Period == State.Period) State.FocusHistory.RemoveAt(State.FocusHistory.Count - 1);
        State.FocusHistory.Add(new(State.Period, focus));
    }
    public void Log(string text) => State.News.Add(new(State.Period, text));
    void Highlight(string title, string text, string? story = null)
    {
        if (story != null) Narrate(story, facts: new() { ["sceneTitle"] = title, ["detail"] = text });
        Log(title + "　" + text);
    }
    public void Advance()
    {
        if (Waiting || State.Phase == LifePhase.エピローグ) return;
        bool child = State.Phase == LifePhase.出生;
        var before = Player.Skills.ToArray();
        if (child) State.Childhood++; else World.Weeks++;
        foreach (var s in World.Students) Train(s, child);
        if (child)
        {
            if (State.Childhood == State.RevealAt)
            {
                Growth.Revealed = true;
                State.Achievements.Add("超常性の目覚め");
                Highlight("超常性の発覚　" + Growth.Gift.Name, Growth.Gift.Reveal, "growth.gift");
            }
            if (State.Childhood == State.MemoryAt)
            {
                var origin = Catalog.Origins.First(o => o.Id == Player.Profile.OriginId);
                State.ChildhoodChoice = R.Pick(origin.Prologue);
            }
            Discover();
            if (State.Childhood == Rules.BirthPeriods) Admit();
        }
        else
        {
            AfterStory();
            SchoolLife();
            CharacterPeriod();
        }
        foreach (var s in World.Students) Evaluate(s);
        State.Delta = Player.Skills.Zip(before, (a, b) => a - b).ToArray();
        if (!child)
        {
            ProgressIncident();
            BeforeMatch();
        }
        else if (State.ChildhoodChoice != null) ChildhoodStory();
    }
    public void Recall(int index)
    {
        if (State.CurrentStory != null) throw new InvalidOperationException("選択肢まで進めてください。");
        var scene = Catalog.Childhood[State.ChildhoodChoice ?? throw new InvalidOperationException()];
        var before = Player.Skills.ToArray();
        Simulation.Recall(Player, scene, index);
        for (int i = 0; i < State.Delta.Length; i++) State.Delta[i] += Player.Skills[i] - before[i];
        Growth.Events.Add(scene.Id);
        State.ChildhoodChoice = null;
        State.Knowledge.Personality = true;
        var option = scene.Options[index];
        Log(scene.Title + "　" + option.Label);
        RememberAnswer("childhood.choice", index.ToString(), $"{option.Skill}が伸び、「{option.Trait}」という一面が分かった。");
        Narrate("childhood.result", facts: new()
        {
            ["sceneTitle"] = scene.Title, ["choice"] = option.Label, ["skill"] = option.Skill,
            ["trait"] = option.Trait, ["memory"] = scene.Id
        });
        Learn(Player);
    }
    void Train(Student s, bool child)
    {
        var d = State.Growth[s.Id];
        bool rest = s.Fatigue >= 68 || s.Recovery > 0 || s.Health < 52;
        d.Practice[d.Focus]++;
        double condition = WeeklyGrowth.Condition(s) * (child ? Rules.ChildGrowth : 1) * (rest ? .55 : 1);
        for (int f = 0; f < Rules.Focuses.Length; f++)
        {
            double amount = (d.Focus == f ? Rules.FocusGrowth : Rules.OtherGrowth) * (1 + d.Bonus("growth:" + f));
            foreach (int i in Rules.Focuses[f].Stats) s.Skills[i] += WeeklyGrowth.Gain(s, i, amount, condition);
        }
        s.Fatigue = Math.Clamp(s.Fatigue + (rest ? -28 : d.Focus < 2 ? 7 : 4), 0, 100);
        s.Health = Math.Clamp(s.Health + (rest ? 7 : .4), 0, 100);
        if (s.Recovery > 0) s.Recovery--;
        if (s.Id == Player.Id)
        {
            if (rest) Log(child ? "家で休んで、軽い練習だけにした。" : "保健室で休養し、軽めの育成を続けた。");
            else Narrate("daily.training");
        }
    }
    public double Read(Student s, string key)
    {
        var d = State.Growth[s.Id];
        return key.Split(':') switch
        {
            ["stat", var n] => s.Skills[int.Parse(n)],
            ["focus", var n] => d.Practice[int.Parse(n)],
            ["skill", var id] => d.Arts.GetValueOrDefault(id),
            ["matches"] => d.Matches,
            ["field"] => d.FieldBattles,
            ["wins"] => s.Wins,
            ["org", var n] => s.Organization == int.Parse(n) ? 1 : 0,
            ["event", var id] => d.Events.Contains(id) ? 1 : 0,
            ["events"] => d.Events.Count,
            ["trust"] => World.Relations.Values.Where(r => r.From == s.Id).Select(r => r.Trust).DefaultIfEmpty().Max(),
            _ => throw new InvalidDataException(key)
        };
    }
    public static string Label(string key) => key.Split(':') switch
    {
        ["stat", var n] => Catalog.Campus.Skills[int.Parse(n)],
        ["focus", var n] => Rules.Focuses[int.Parse(n)].Name + "経験",
        ["skill", var id] => Curriculum.ByArt[id].Name,
        ["matches"] => "模擬戦",
        ["field"] => "実戦",
        ["wins"] => "勝利",
        ["org", var n] => Catalog.Campus.Organizations[int.Parse(n)] + "所属",
        ["event", "omen"] => "前兆を経験",
        ["events"] => "重要経験",
        ["trust"] => "最高信頼",
        _ => key
    };
    public double Probability(Student s)
    {
        var d = State.Growth[s.Id];
        if (!d.Revealed || d.Rank == 3) return 0;
        int count = d.Gift.Conditions.Count(c => Read(s, c.Key) >= c.Targets[d.Rank - 1]);
        return d.Gift.Chance[d.Rank - 1][count];
    }
    void Evaluate(Student s)
    {
        var d = State.Growth[s.Id];
        if (d.Rank < 3 && d.Revealed && R.Chance(Probability(s)))
        {
            d.Rank++;
            if (s.Id == Player.Id)
            {
                State.Goals++;
                if (d.Rank == 3) State.Achievements.Add("超常性の開花");
                Highlight(d.Gift.Name + "　ランク " + Curriculum.Ranks[d.Rank], d.Gift.RankEvents[d.Rank - 2] +
                    $"\n{Curriculum.EffectName(d.Gift.Effect)}　+{Curriculum.EffectAmount(d.Gift.Effect, d.Gift.Values[d.Rank - 1])}",
                    d.Rank == 3 ? "growth.peak" : "growth.rank");
            }
        }
        Learn(s);
    }
    void Learn(Student s)
    {
        var d = State.Growth[s.Id];
        List<string> mastered = [];
        bool changed;
        do
        {
            changed = false;
            foreach (var art in Curriculum.Arts)
            {
                int rank = d.Arts.GetValueOrDefault(art.Id);
                if (rank >= 5 || !art.Conditions.All(c => Read(s, c.Key) >= c.Targets[rank])) continue;
                d.Arts[art.Id] = ++rank;
                changed = true;
                if (s.Id != Player.Id) continue;
                State.Goals++;
                string label = art.Name + "　ランク " + Curriculum.Ranks[rank];
                State.RecentArts.Add(label);
                if (rank == 5) State.Achievements.Add("技能の達人");
                string effect = $"{Curriculum.EffectName(art.Effect)}　+{Curriculum.EffectAmount(art.Effect, art.Values[rank - 1])}";
                if (rank == 5) mastered.Add(label + "　" + effect);
                else if (d.Arts.Count == 1 && rank == 1) Highlight("初めての技能", label + "\n" + effect, "growth.first");
                else Log(label);
            }
        } while (changed);
        if (mastered.Count > 0) Highlight("技能を極めた", string.Join("\n", mastered), "growth.mastered");
    }
    void Snapshot() => State.Checkpoints.Add(new(State.Phase, State.Period, [.. Player.Skills]));
}
