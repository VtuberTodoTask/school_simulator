using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AcademyLife.Core;

return Run(args);

static int Run(string[] args)
{
    const string usage = "AcademyLife.Headless --seed 42 --runs 100 --policy balanced|study|training|social|organization|rest --output report.json|report.csv";
    if (args.Contains("--help")) { Console.WriteLine(usage); return 0; }
    try
    {
        int seed = 42, runs = 1;
        string policy = "balanced";
        string? output = null;
        for (int i = 0; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length) throw new ArgumentException(usage);
            string value = args[i + 1];
            switch (args[i])
            {
                case "--seed": seed = int.Parse(value, CultureInfo.InvariantCulture); break;
                case "--runs": runs = int.Parse(value, CultureInfo.InvariantCulture); break;
                case "--policy": policy = value; break;
                case "--output": output = value; break;
                default: throw new ArgumentException(usage);
            }
        }
        var allocation = policy switch {
            "balanced" => WeeklyPolicy.Balanced, "study" => new(6, 1, 1, 1, 1), "training" => new(1, 6, 1, 1, 1),
            "social" => new(1, 1, 6, 1, 1), "organization" => new(1, 1, 1, 6, 1), "rest" => new(1, 1, 1, 1, 6),
            _ => throw new ArgumentException(usage)
        };
        if (runs <= 0) throw new ArgumentException("--runs は正の整数です。");
        if (output != null && Path.GetExtension(output).ToLowerInvariant() is not (".json" or ".csv"))
            throw new ArgumentException("出力形式は .json または .csv です。");
        var timer = Stopwatch.StartNew();
        List<Report> rows = [];
        for (int run = 0; run < runs; run++)
        {
            var sim = Simulation.Enroll(unchecked(seed + run), "検証生", "その他");
            sim.SetPolicy(allocation);
            var w = sim.World;
            while (w.Record == null)
            {
                if (w.Pending != null) sim.Answer(0);
                else sim.AdvanceWeek();
            }
            var r = w.Record;
            rows.Add(new(w.Seed, policy, r.World, r.Role, r.Weeks, r.FinalSkills.Zip(r.InitialSkills, (a, b) =>
                Math.Round(a - b, 2)).ToArray(), w.Player.EverDated, w.Player.Contacts, r.Organization,
                r.Rank, w.Battles.Count(x => x.Request.Match), w.Battles.Count(x => !x.Request.Match),
                w.Battles.Sum(x => x.Performances.Count(p => p.Recovery > 0)), r.Ending, w.Story.Hero));
        }
        timer.Stop();
        var roles = rows.GroupBy(r => r.Role).ToDictionary(g => g.Key, g => g.Count());
        var json = JsonSerializer.Serialize(new { elapsedSeconds = timer.Elapsed.TotalSeconds, roles, runs = rows },
            new JsonSerializerOptions(Catalog.Json) { WriteIndented = true });
        if (output == null) Console.WriteLine(json);
        else
        {
            File.WriteAllText(output, Path.GetExtension(output).Equals(".csv", StringComparison.OrdinalIgnoreCase) ? Csv(rows) : json, new UTF8Encoding(true));
            Console.WriteLine($"{rows.Count}周 / {timer.Elapsed.TotalSeconds:F2}秒 / {string.Join("、", roles.Select(x => $"{x.Key} {x.Value}"))} / {output}");
        }
        return 0;
    }
    catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException or IOException or UnauthorizedAccessException)
    { Console.Error.WriteLine(ex.Message); return 2; }
}

static string Csv(IEnumerable<Report> rows)
{
    var text = new StringBuilder("seed,policy,world,role,weeks,dated,contacts,organization,rank,matches,battles,injuries,ending,heroId,");
    text.AppendLine(string.Join(",", Catalog.Campus.Skills));
    foreach (var r in rows)
    {
        object?[] fields = [r.Seed, r.Policy, r.World, r.Role, r.Weeks, r.Dated, r.Contacts, r.Organization,
            r.Rank, r.Matches, r.Battles, r.Injuries, r.Ending, r.HeroId, ..r.Growth.Cast<object>()];
        text.AppendLine(string.Join(",", fields.Select(v => "\"" + Convert.ToString(v, CultureInfo.InvariantCulture)?.Replace("\"", "\"\"") + "\"")));
    }
    return text.ToString();
}
record Report(int Seed, string Policy, string World, string Role, int Weeks, double[] Growth, bool Dated,
    int Contacts, string Organization, string Rank, int Matches, int Battles, int Injuries, string Ending, int? HeroId);
