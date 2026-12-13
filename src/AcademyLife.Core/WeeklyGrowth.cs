namespace AcademyLife.Core;

public record GrowthBand(double From, double Factor);
public record RestRates(double Fatigue, double Health, double Happiness, double Energy);
public readonly record struct WeekEndVitals(double Fatigue, double Health, double Happiness, double Energy);
public record GrowthRules(double BaseRate, Dictionary<string, double>[] Activities, GrowthBand[] Bands,
    double NormalFatigue, double FatiguePenalty, double HealthThreshold, double HealthPenalty,
    double InjuredFactor, double MinCondition, RestRates Rest, double BonusScale);

public static class WeeklyGrowth
{
    public const int Maximum = 100;
    static GrowthRules Rules => Catalog.Growth;
    public static readonly int[][] ActivitySkills = Rules.Activities.Select(group =>
        group.Keys.Select(name => Array.IndexOf(Catalog.Campus.Skills, name)).ToArray()).ToArray();
    static readonly double[][] Workloads = Enumerable.Range(0, 5).Select(BuildWorkload).ToArray();

    static double[] BuildWorkload(int focus)
    {
        var weights = WeeklyPolicy.For(focus).Values();
        var result = new double[Catalog.Campus.Skills.Length];
        for (int activity = 0; activity < weights.Length; activity++)
        {
            foreach (var (name, ratio) in Rules.Activities[activity])
            {
                int index = Array.IndexOf(Catalog.Campus.Skills, name);
                if (index < 0 || ratio <= 0) throw new InvalidDataException($"成長対象を確認してください。{name}");
                // Shared skills receive the strongest applicable workload once.
                result[index] = Math.Max(result[index], weights[activity] * ratio);
            }
        }
        if (result.Contains(0)) throw new InvalidDataException("週間成長に含まれていない能力があります。");
        return result;
    }

    public static double Condition(Student s)
    {
        double fatigue = Math.Max(0, s.Fatigue - Rules.NormalFatigue) * Rules.FatiguePenalty;
        double health = Math.Max(0, Rules.HealthThreshold - s.Health) * Rules.HealthPenalty;
        return Math.Max(Rules.MinCondition, (1 - fatigue - health) * (s.Recovery > 0 ? Rules.InjuredFactor : 1));
    }

    public static WeekEndVitals PredictWeekEnd(Student p, WeeklyPolicy policy)
    {
        var life = Catalog.Rules.WeeklyLife;
        var rest = Rules.Rest;
        int weight = policy.Rest;
        double fatigue = Math.Clamp(p.Fatigue - rest.Fatigue * weight, 0, 100);
        double health = p.Health + rest.Health * weight + (fatigue < life.HealthyFatigue ? life.HealthRecovery : -life.HealthLoss);
        return new(fatigue, Math.Clamp(health, 0, 100), Math.Clamp(p.Happiness + rest.Happiness * weight, 0, 100),
            Math.Clamp(100 - fatigue * life.EnergyCost + rest.Energy * weight, 0, 100));
    }

    public static double Band(double value)
    {
        if (value >= Maximum) return 0;
        for (int i = Rules.Bands.Length - 1; i >= 0; i--)
            if (value >= Rules.Bands[i].From) return Rules.Bands[i].Factor;
        return Rules.Bands[0].Factor;
    }

    public static double Gain(Student s, int skill, double baseAmount, double condition)
    {
        double current = s.Skills[skill];
        return Math.Min(Maximum - current, baseAmount * s.Talent[skill] * condition * Band(current));
    }

    public static double Predict(Student s, WeeklyPolicy policy, int skill, double condition) =>
        Gain(s, skill, Rules.BaseRate * Workloads[policy.Focus][skill], condition);
}
