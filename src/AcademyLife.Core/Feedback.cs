using System.Text.Json.Serialization;

namespace AcademyLife.Core;

// Snapshot only attributes the student can see, including their own directed feelings.
public sealed record PublicSnapshot(double[] Values, Dictionary<int, double[]> Feelings)
{
    static readonly string[] Fields = [.. Catalog.Campus.Skills, "健康", "幸福", "気力", "疲労", "認知度", "所属", "役職", "交際", "負傷"];
    public static readonly string[] Emotions = ["信頼", "恋愛", "敵意", "嫌悪"];
    static readonly double[] Neutral = [0, 0, 0, 0];

    public static PublicSnapshot Capture(WorldState w, int? peer = null, bool all = false, Student? subject = null)
    {
        var p = subject ?? w.Player;
        Dictionary<int, double[]> feelings = [];
        if (all)
            foreach (var person in w.Students) Add(person.Id);
        else if (peer is int id) Add(id);
        void Add(int other)
        {
            if (w.FindRelation(p.Id, other) is { } r) feelings[other] = [r.Trust, r.Love, r.Hostility, r.Dislike];
        }
        return new([.. p.Skills, p.Health, p.Happiness, p.Energy, p.Fatigue, p.Fame, p.Organization,
            p.Organization == 0 ? -1 : p.Rank, p.Partner ?? -1, p.Recovery], feelings);
    }

    public List<StatChange> Compare(PublicSnapshot end, WorldState w, string cause)
    {
        List<StatChange> changes = [];
        for (int i = 0; i < Fields.Length; i++)
        {
            double a = Values[i], b = end.Values[i];
            if (a != b) changes.Add(new(Fields[i], null, "", a, b, Label(Fields[i], (int)a), Label(Fields[i], (int)b), cause));
        }
        foreach (int id in Feelings.Keys.Union(end.Feelings.Keys))
        {
            var a = Feelings.GetValueOrDefault(id, Neutral);
            var b = end.Feelings.GetValueOrDefault(id, Neutral);
            for (int i = 0; i < Emotions.Length; i++)
                if (a[i] != b[i]) changes.Add(new(Emotions[i], id, w.Students[id].Name, a[i], b[i], null, null, cause));
        }
        return changes;

        string? Label(string field, int value) => field switch
        {
            "所属" => Catalog.Campus.Organizations[value],
            "役職" => value < 0 ? "なし" : Catalog.Campus.Ranks[value],
            "交際" => value < 0 ? "なし" : w.Students[value].Name,
            _ => null
        };
    }
}

public sealed record StatChange(string Field, int? Peer, string Person, double Before, double After,
    string? BeforeLabel, string? AfterLabel, string Cause)
{
    public double? Delta => BeforeLabel == null ? After - Before : null;
    public static string Signed(double d) => (d > 0 ? "+" : "") + (Math.Abs(d) is > 0 and < 0.01 ? d.ToString("G2") : d.ToString("0.##"));
    public string Describe()
    {
        string subject = Peer == null ? Field : $"{Person}への{Field}";
        return Delta is double d ? $"{subject}　{Before:0.##} → {After:0.##}（{Signed(d)}）" :
            $"{subject}　{BeforeLabel} → {AfterLabel}";
    }
}

public sealed class WeekReport
{
    public int Week { get; set; }
    public PublicSnapshot? Opening { get; set; }
    public List<StatChange> Transactions { get; set; } = [];
    public List<StatChange> Totals { get; set; } = [];
    public int EventCount { get; set; }
    public static string Date(int week)
    {
        if (week <= 0) return "入学の日";
        int local = (week - 1) % 52, monthIndex = local * 12 / 52;
        int monthWeek = local - (monthIndex * 52 + 11) / 12 + 1;
        return $"{(week - 1) / 52 + 1}年生　{(monthIndex + 3) % 12 + 1}月 第{monthWeek}週";
    }
}

public sealed partial class Simulation
{
    List<StatChange> Measure(PublicSnapshot? before, string cause, int? peer = null, bool all = false)
    {
        if (before == null) return [];
        var changes = before.Compare(PublicSnapshot.Capture(World, peer, all), World, cause);
        World.CurrentReport?.Transactions.AddRange(changes);
        return changes;
    }

    void CloseReport()
    {
        var w = World;
        if (w.CurrentReport is not { Opening: { } opening } report) return;
        var sources = report.Transactions.ToLookup(c => (c.Field, c.Peer), c => c.Cause);
        report.Totals = opening.Compare(PublicSnapshot.Capture(w, all: true), w, "週間活動")
            .Select(c => c with { Cause = string.Join("・", sources[(c.Field, c.Peer)].Distinct().DefaultIfEmpty(c.Cause)) }).ToList();
        report.Opening = null;
        report.EventCount = Diary.Entries.Count(e => e.Week == report.Week);
        w.Reports.Add(report);
        w.CurrentReport = null;
    }
}
