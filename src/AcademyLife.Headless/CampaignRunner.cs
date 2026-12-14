using System.Diagnostics;
using System.Text.Json;
using AcademyLife.Core;

internal static class CampaignRunner
{
    static readonly string[] policies = ["body", "combat", "knowledge", "mind", "social", "gift", "switch"];
    static readonly string[] routes = ["rescue", "field", "evidence", "calm", "accord"];
    public static int Run(string[] args)
    {
        int seed = 42, runs = 1;
        string policy = "all";
        string? output = null, transcript = null;
        if (args.Contains("--help"))
        {
            Console.WriteLine("--seed 42 --runs 10 --policy all|body|combat|knowledge|mind|social|gift|switch --output report.json [--transcript story.md]");
            return 0;
        }
        for (int i = 0; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length) throw new ArgumentException(args[i]);
            switch (args[i])
            {
                case "--seed": seed = int.Parse(args[i + 1]); break;
                case "--runs": runs = int.Parse(args[i + 1]); break;
                case "--policy": policy = args[i + 1]; break;
                case "--transcript": transcript = args[i + 1]; break;
                case "--output": output = args[i + 1]; break;
                default: throw new ArgumentException(args[i]);
            }
        }
        if (runs < 1 || policy != "all" && !policies.Contains(policy)) throw new ArgumentException("育成方針・周回数を確認してください。");
        using var writer = transcript == null ? null : new StreamWriter(transcript);
        var results = new List<object>();
        for (int n = 0; n < runs; n++)
            foreach (var strategy in policy == "all" ? policies : [policy])
            {
                var c = Campaign.Birth(seed + n, "検証生", "その他");
                var birth = c.Player.Skills.ToArray();
                var time = Stopwatch.StartNew();
                int decisions = 0;
                while (c.State.Phase != LifePhase.エピローグ)
                {
                    while (c.State.CurrentStory != null) c.SkipEvent();
                    int focus = Array.IndexOf(policies, strategy);
                    if (strategy == "switch") focus = c.World.Weeks < Curriculum.Rules.YearPeriods ? 2 : 1;
                    if (strategy == "gift") focus = c.Growth.Revealed ?
                        int.Parse(c.Growth.Gift.Conditions.First(r => r.Key.StartsWith("focus:")).Key[6..]) : 0;
                    c.SetFocus(focus);
                    if (c.State.ChildhoodChoice != null) { c.Recall(0); decisions++; }
                    else if (c.World.StagedBattle != null) c.FinishBattle();
                    else if (c.State.Deciding)
                    {
                        var route = Coup.Definition.Routes.First(r => r.Id == routes[focus]);
                        c.Intervene(c.Available(route) ? route.Id : "observe");
                        decisions++;
                    }
                    else c.Advance();
                }
                while (c.State.CurrentStory != null) c.SkipEvent();
                var album = c.Album() with { Stories = [] };
                results.Add(new { strategy, birth, decisions, milliseconds = time.ElapsedMilliseconds, album });
                if (writer != null)
                {
                    writer.WriteLine($"# {album.Name}の記録（シード {album.Seed}・{strategy}）");
                    var notices = new Queue<LogEntry>(c.State.News.Where(n => n.Text.StartsWith("次期の予定　", StringComparison.Ordinal)));
                    foreach (var e in c.State.Stories)
                    {
                        while (notices.TryPeek(out var notice) && notice.Week < e.Context.Period)
                        {
                            writer.WriteLine($"\n## 通算{notice.Week}期　育成手帳\n");
                            writer.WriteLine(notices.Dequeue().Text.ReplaceLineEndings("\n\n") + "\n");
                        }
                        writer.WriteLine($"\n## 通算{e.Context.Period}期　{e.Title}\n");
                        if (e.Context.Id == "coup.outbreak")
                        {
                            foreach (var fact in e.Context.Notes) writer.WriteLine($"- {fact}");
                            writer.WriteLine();
                        }
                        foreach (var line in e.Scenes)
                        {
                            string who = line.Speaker == "" ? "" : e.Context.Cast[line.Speaker].Name;
                            writer.WriteLine((who == "" ? line.Text : $"**{who}**　{line.Text}").ReplaceLineEndings("\n\n") + "\n");
                        }
                        if (e.Context.Answer != "")
                            writer.WriteLine($"選択　{e.Context.Choices.Single(o => o.Id == e.Context.Answer).Label}\n");
                    }
                }
            }
        var json = JsonSerializer.Serialize(results, Catalog.Json);
        if (output == null) Console.WriteLine(json);
        else File.WriteAllText(output, json);
        return 0;
    }
}
