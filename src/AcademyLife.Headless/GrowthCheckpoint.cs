using AcademyLife.Core;

internal sealed record GrowthCheckpoint(int Week, int Focus, double[] Skills, double Health, double Fatigue,
    double Happiness, double Energy, int Appearances, int Wins, double? WinRate, double? MeanEvaluation,
    double Fame, string Organization, string Rank)
{
    public static GrowthCheckpoint Capture(WorldState w)
    {
        var p = w.Player;
        var results = w.Battles.SelectMany(b => b.Performances).Where(s => s.Student == p.Id).ToArray();
        int n = results.Length;
        return new(w.Weeks, p.Policy.Focus, [.. p.Skills], p.Health, p.Fatigue, p.Happiness, p.Energy, n,
            p.Wins, n > 0 ? (double)p.Wins / n : null, n > 0 ? results.Average(r => r.Points) : null,
            p.Fame, Catalog.Campus.Organizations[p.Organization], p.Organization == 0 ? "役職なし" : Catalog.Campus.Ranks[p.Rank]);
    }
}
