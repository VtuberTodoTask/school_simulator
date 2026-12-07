using System.Text.Json.Serialization;

namespace AcademyLife.Core;

public enum AdmissionPhase { Enrolled, Prologue, Introduction }
public record OriginSkill(int[] Range, int Initial, double Talent, int Cap);
public record Temperament(int Curiosity = 0, int Discipline = 0, int Sociability = 0, int Ambition = 0);
public record OriginDefinition(string Id, string Name, string Description, int Weight,
    Dictionary<string, OriginSkill> Skills, Temperament Temperament, string[] Traits, string[] Prologue, int[]? HealthRange = null);
public record BirthDefinition(string Id, string? PublicName, string? PublicDescription, int Weight, int Initial,
    double Talent, int Cap, string[] Skills, string? Trait, bool SingleSpecialty = false, int OtherInitial = 0, double OtherTalent = 0);
public record BirthTable(int OrdinaryWeight, BirthDefinition[] Variants);
public record ChildhoodOption(string Label, int Order, int Good, string Skill, string Trait);
public record ChildhoodEvent(string Id, string Title, string Body, string Personality, ChildhoodOption[] Options);
public record ChildhoodMemory(string EventId, int Option, string Title, string Action);
public record PublicBackground(string Origin, string Description, string? Birth, string? BirthDescription,
    string EntryAlignment, string Alignment, string[] Traits, ChildhoodMemory[] Memories);

public sealed class LifeProfile
{
    public string? OriginId { get; set; }
    public string? BirthId { get; set; }
    public int Order { get; set; }
    public int Good { get; set; }
    public string? EntryAlignment { get; set; }
    public List<string> Traits { get; set; } = [];
    public List<ChildhoodMemory> Memories { get; set; } = [];
    [JsonIgnore]
    public string Alignment =>
        (Order >= 12 ? "秩序" : Order <= -12 ? "混沌" : "中立") + "・" +
        (Good >= 12 ? "善" : Good <= -12 ? "悪" : "中庸");

    public void Shift(int order, int good)
    {
        Order = Math.Clamp(Order + order, -100, 100);
        Good = Math.Clamp(Good + good, -100, 100);
    }

    public PublicBackground Public()
    {
        var origin = Catalog.Origins.FirstOrDefault(o => o.Id == OriginId);
        var birth = Catalog.Births.Variants.FirstOrDefault(b => b.Id == BirthId);
        return new(origin?.Name ?? "出自の記録なし", origin?.Description ?? "", birth?.PublicName, birth?.PublicDescription,
            EntryAlignment ?? "記録なし", Alignment, [.. Traits], [.. Memories]);
    }

    public int Affinity(int activity) => Traits.Count(trait => TraitActivity(trait) == activity);
    static int TraitActivity(string trait) => trait switch
    {
        "探究心" or "観察眼" or "工作好き" or "集中力" => 0,
        "持久力" or "即興力" or "粘り強さ" => 1,
        "助け合い" or "聞き上手" or "商才" => 2,
        "段取り上手" or "礼節" => 3,
        "収集癖" or "生活力" or "ペース配分" => 4,
        _ => -1
    };
}

public static class StudentAssessment
{
    public static string TalentRank(double v) => v switch { >= 1.45 => "S", >= 1.25 => "A", >= 1.05 => "B", >= .90 => "C", >= .75 => "D", _ => "E" };
    public static string CapRank(int v) => v switch { >= 100 => "S", >= 94 => "A", >= 87 => "B", >= 80 => "C", >= 73 => "D", _ => "E" };
    public static string Strengths(Student s)
    {
        int best = Enumerable.Range(0, 16).MaxBy(i => s.Skills[i]);
        int future = Enumerable.Range(0, 16).MaxBy(i => s.Talent[i] * (s.Cap[i] - s.Skills[i]));
        var names = Catalog.Campus.Skills;
        return $"現在の得意分野は{names[best]}（{s.Skills[best]:0}）。伸びしろは{names[future]}（適性 {TalentRank(s.Talent[future])}・潜在 {CapRank(s.Cap[future])}）。";
    }
}

public sealed partial class Simulation
{
    static int Temper(Student s, string name) => name switch
    {
        "curiosity" => s.Curiosity,
        "discipline" => s.Discipline,
        "sociability" => s.Sociability,
        "ambition" => s.Ambition,
        _ => throw new InvalidDataException(name)
    };

    void GenerateBackground(Student s)
    {
        var origin = Catalog.Origins[R.Weighted(Catalog.Origins.Select(o => o.Weight).ToArray())];
        var variants = Catalog.Births.Variants;
        int roll = R.Weighted([Catalog.Births.OrdinaryWeight, .. variants.Select(b => b.Weight)]);
        var birth = roll == 0 ? null : variants[roll - 1];
        s.Profile.OriginId = origin.Id;
        s.Profile.BirthId = birth?.Id;
        s.Profile.Traits.AddRange(origin.Traits);
        if (birth?.Trait is { } trait && !s.Profile.Traits.Contains(trait)) s.Profile.Traits.Add(trait);
        s.Discipline = Math.Clamp(s.Discipline + origin.Temperament.Discipline, 0, 100);
        s.Curiosity = Math.Clamp(s.Curiosity + origin.Temperament.Curiosity, 0, 100);
        s.Sociability = Math.Clamp(s.Sociability + origin.Temperament.Sociability, 0, 100);
        s.Ambition = Math.Clamp(s.Ambition + origin.Temperament.Ambition, 0, 100);
        if (origin.HealthRange is { } health) s.Health = health[0] + R.Index(health[1] - health[0] + 1);
        int specialty = birth?.SingleSpecialty == true ? R.Index(16) : -1;
        for (int i = 0; i < 16; i++)
        {
            var name = Campus.Skills[i];
            var modifier = origin.Skills.GetValueOrDefault(name);
            int min = modifier?.Range[0] ?? Rules.InitialMin;
            int max = modifier?.Range[1] ?? Rules.InitialMax;
            bool applies = birth != null && (specialty >= 0 ? i == specialty : birth.Skills.Length == 0 || birth.Skills.Contains(name));
            int initial = min + R.Index(max - min + 1) + (modifier?.Initial ?? 0);
            int cap = Rules.CapMin + R.Index(Rules.CapMax - Rules.CapMin + 1) + (modifier?.Cap ?? 0);
            double talent = Rules.TalentMin + R.Unit() * (Rules.TalentMax - Rules.TalentMin) + (modifier?.Talent ?? 0);
            if (applies) { initial += birth!.Initial; cap += birth.Cap; talent += birth.Talent; }
            else if (birth != null) { initial += birth.OtherInitial; talent += birth.OtherTalent; }
            s.Cap[i] = Math.Clamp(cap, 45, 100);
            s.Skills[i] = Math.Clamp(initial, 1, s.Cap[i]);
            s.Talent[i] = Math.Clamp(talent, .4, 1.9);
        }
    }

    string[] ChildhoodPlan(Student s)
    {
        var pool = Catalog.Origins.First(o => o.Id == s.Profile.OriginId).Prologue.ToList();
        List<string> plan = [];
        while (plan.Count < 3)
        {
            int index = R.Weighted(pool.Select(id => 20 + Temper(s, Catalog.Childhood[id].Personality)).ToArray());
            plan.Add(pool[index]); pool.RemoveAt(index);
        }
        return [.. plan];
    }

    void NpcChildhood(Student s)
    {
        foreach (string id in ChildhoodPlan(s))
        {
            var scene = Catalog.Childhood[id];
            int Weight(ChildhoodOption option)
            {
                double orderPreference = (s.Discipline - 50) / 50.0 + s.Profile.Order / 100.0;
                double socialPreference = (s.Sociability - s.Ambition) / 100.0 + s.Profile.Good / 100.0;
                return Math.Max(2, (int)(28 + orderPreference * option.Order + socialPreference * option.Good));
            }
            Recall(s, scene, R.Weighted(scene.Options.Select(Weight).ToArray()));
        }
        s.Profile.EntryAlignment = s.Profile.Alignment;
    }

    static void Recall(Student s, ChildhoodEvent scene, int option)
    {
        if ((uint)option >= scene.Options.Length) throw new ArgumentOutOfRangeException(nameof(option));
        var answer = scene.Options[option];
        int skill = Array.IndexOf(Campus.Skills, answer.Skill);
        s.Skills[skill] = Math.Min(s.Cap[skill], s.Skills[skill] + 2);
        s.Profile.Shift(answer.Order, answer.Good);
        if (!s.Profile.Traits.Contains(answer.Trait)) s.Profile.Traits.Add(answer.Trait);
        s.Profile.Memories.Add(new(scene.Id, option, scene.Title, answer.Label));
    }

    public ChildhoodEvent CurrentChildhood => World.Admission == AdmissionPhase.Prologue ?
        Catalog.Childhood[World.ProloguePlan[World.Player.Profile.Memories.Count]] : throw new InvalidOperationException("入学前の回答は完了しています。");

    public void AnswerChildhood(int option)
    {
        var w = World;
        Recall(w.Player, CurrentChildhood, option);
        if (w.Player.Profile.Memories.Count < w.ProloguePlan.Length) return;
        w.Player.Profile.EntryAlignment = w.Player.Profile.Alignment;
        FinishEnrollment();
        w.Admission = AdmissionPhase.Introduction;
    }

    public void OpenSchool()
    {
        if (World.Admission != AdmissionPhase.Introduction) throw new InvalidOperationException("人物紹介から入学してください。");
        World.Admission = AdmissionPhase.Enrolled;
    }
}
