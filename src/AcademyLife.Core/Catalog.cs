using System.Text.Json;
using System.Text.Json.Serialization;

namespace AcademyLife.Core;

public record Academy(string Name, string Culture, string[] Family, string[] Given);
public record Campus(Academy[] Academies, string[] Appearances, string[] Origins, string[] Genders,
    string[] Organizations, string[] Ranks, string[] Facilities, string[] Activities, string[] Skills);
public record Rules(int InitialMin, int InitialMax, int CapMin, int CapMax, double TalentMin, double TalentMax,
    double Growth, bool PlayerCandidateBias, int HeroPercent, int FriendPercent, bool ExclusiveEmotions,
    double InjuryChance, int DatingThreshold, double BreakupChance,
    WeeklyLife WeeklyLife);
public record WeeklyLife(int FreePeriods, double ClassGrowth, double RestGrowth, double BattleGrowth,
    double FatigueDivisor, double ForcedRestFatigue, double ForcedRestHealth, double ClinicHealth,
    double RestRelief, double TrainingFatigue, double OtherFatigue, double HealthyFatigue, double HealthRecovery,
    double HealthLoss, double ClinicRecovery, double HappinessGain, double HappinessLoss, double EnergyCost);
public record EventNode(int Week, string Notice, string Prompt, string Yes, string No, string Kind, string Scene);
public record ScenarioDefinition(string Id, string Name, int Weight, string Objective, int Skill, int Organization,
    int CandidateCount, int FriendCount, int Threshold, bool ReplaceMissing, EventNode[] Nodes, string[] Endings);

public static class Catalog
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)
    };
    static T Read<T>(string name) => JsonSerializer.Deserialize<T>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", name + ".json")), Json)
        ?? throw new InvalidDataException(name);
    public static Campus Campus { get; } = Read<Campus>("campus");
    public static Rules Rules { get; } = Read<Rules>("rules");
    public static OriginDefinition[] Origins { get; } = Read<OriginDefinition[]>("origins");
    public static BirthTable Births { get; } = Read<BirthTable>("births");
    public static IReadOnlyDictionary<string, ChildhoodEvent> Childhood { get; } =
        Read<ChildhoodEvent[]>("prologue").ToDictionary(e => e.Id);
    public static ArenaRules Arena { get; } = Read<ArenaRules>("arena");
    public static ScenarioDefinition[] Scenarios { get; } = Read<ScenarioDefinition[]>("scenarios");
}

// SplitMix64. The counter alone is sufficient to resume the sequence.
public sealed class RandomStream
{
    public ulong State { get; set; }
    public ulong Next()
    {
        ulong z = State += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
    public double Unit() => (Next() >> 11) * (1.0 / (1UL << 53));
    public int Index(int count) => count > 0 ? (int)(Unit() * count) : throw new ArgumentOutOfRangeException(nameof(count));
    public bool Chance(double p) => Unit() < p;
    public T Pick<T>(IReadOnlyList<T> items) => items[Index(items.Count)];
    public int Weighted(IReadOnlyList<int> weights)
    {
        int roll = Index(weights.Sum());
        for (int i = 0; i < weights.Count; i++)
            if ((roll -= weights[i]) < 0) return i;
        throw new InvalidDataException("抽選重みが不正です。");
    }
}
