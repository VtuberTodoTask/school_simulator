using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AcademyLife.Core;

return args.FirstOrDefault() == "--legacy" ? Run(args[1..]) : CampaignRunner.Run(args);

static int Run(string[] args)
{
    const string usage = "AcademyLife.Headless --seed 42 --runs 100 --policy study|training|social|organization|rest --output report.json|report.csv [--prologue 1,2,3] [--switch-at 53:training] [--diary play.md] [--battle-log battles.json (1周)]";
    if (args.Contains("--help")) { Console.WriteLine(usage); return 0; }
    try
    {
        int seed = 42, runs = 1;
        string policy = "study";
        int switchWeek = 0;
        string? switchPolicy = null;
        int[] answers=[0,0,0];
        string? output = null;
        string? diary = null, battleLog = null;
        for (int i = 0; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length) throw new ArgumentException(usage);
            string value = args[i + 1];
            switch (args[i])
            {
                case "--seed": seed = int.Parse(value, CultureInfo.InvariantCulture); break;
                case "--runs": runs = int.Parse(value, CultureInfo.InvariantCulture); break;
                case "--policy": policy = value == "balanced" ? "study" : value; break;
                case "--switch-at":
                    string[] parts = value.Split(':');
                    if (parts.Length != 2 || !int.TryParse(parts[0], out switchWeek) || switchWeek is < 2 or > 156)
                        throw new ArgumentException("--switch-at は変更する週と方針を 53:training の形式で指定します。");
                    switchPolicy = parts[1];
                    break;
                case "--prologue":
                    answers=value.Split(',').Select(n=>int.Parse(n,CultureInfo.InvariantCulture)-1).ToArray();
                    if(answers.Length!=3 || answers.Any(n=>n is <0 or >2)) throw new ArgumentException("--prologue は1〜3の回答を3件指定します。");
                    break;
                case "--output": output = value; break;
                case "--diary": diary = value; break;
                case "--battle-log": battleLog = value; break;
                default: throw new ArgumentException(usage);
            }
        }
        string[] policies=["study","training","social","organization","rest"];
        int focus=Array.IndexOf(policies,policy);
        if(focus<0 || switchPolicy != null && !policies.Contains(switchPolicy)) throw new ArgumentException(usage);
        var allocation=WeeklyPolicy.For(focus);
        if (runs <= 0) throw new ArgumentException("--runs は正の整数です。");
        if (diary != null && (runs != 1 || !Path.GetExtension(diary).Equals(".md", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("--diary は1周のプレイ記録を .md に出力します。");
        if (output != null && Path.GetExtension(output).ToLowerInvariant() is not (".json" or ".csv"))
            throw new ArgumentException("出力形式は .json または .csv です。");
        if (battleLog != null && (runs != 1 || !Path.GetExtension(battleLog).Equals(".json",StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("--battle-log は1周の競技履歴を .json に出力します。");
        if (battleLog != null && output != null && string.Equals(Path.GetFullPath(battleLog),Path.GetFullPath(output),StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("競技履歴と集計には別の出力先を指定してください。");
        var timer = Stopwatch.StartNew();
        List<Report> rows = [];
        for (int run = 0; run < runs; run++)
        {
            var sim = Simulation.Enroll(unchecked(seed + run), "検証生", "その他", answers);
            sim.SetPolicy(allocation);
            var w = sim.World;
            List<GrowthCheckpoint> checkpoints = [GrowthCheckpoint.Capture(w)];
            HashSet<int> weeks = [4, 13, 52, 104, 156];
            if (switchWeek > 0)
                foreach (int offset in new[] { -1, 3, 12 }) weeks.Add(switchWeek + offset);
            while (w.Record == null)
            {
                if (switchPolicy != null && w.Weeks == switchWeek - 1 && w.Phase == WeekPhase.Start)
                    sim.SetPolicy(WeeklyPolicy.For(Array.IndexOf(policies, switchPolicy)));
                ReadForward(w);
                if (w.Pending != null) sim.Answer(0);
                else sim.AdvanceWeek();
                if (weeks.Remove(w.Weeks)) checkpoints.Add(GrowthCheckpoint.Capture(w));
            }
            ReadForward(w);
            var r = w.Record;
            if (diary != null) WriteDiary(diary, w, policy);
            if (battleLog != null)
            {
                var ledger = new { w.Seed, w.PlayerId, Students = w.Students.Select(s=>new {s.Id,s.Name}),
                    w.Battles, Followups = w.Diary.Entries.Where(e=>e.BattleWeek.HasValue) };
                File.WriteAllText(battleLog,JsonSerializer.Serialize(ledger,Catalog.Json));
            }
            var personal=w.Battles.SelectMany(b=>b.Performances).Where(p=>p.Student==w.PlayerId).ToList();
            rows.Add(new(w.Seed, policy, r.World, r.Role, r.Weeks, r.FinalSkills.Zip(r.InitialSkills, (a, b) =>
                Math.Round(a - b, 2)).ToArray(), w.Player.EverDated, w.Player.Contacts, r.Organization,
                r.Rank, w.Battles.Count(x => x.Request.Match), w.Battles.Count(x => !x.Request.Match),
                w.Battles.Sum(x => x.Performances.Count(p => p.Recovery > 0)), r.Ending, w.Story.Hero,
                w.Diary.Entries.Count, w.Diary.Entries.GroupBy(e => e.Category).ToDictionary(g => g.Key, g => g.Count()),
                w.Diary.DedicatedScreens, w.ChoiceStops,
                w.Reports.Count(report => report.EventCount == 0), w.Battles.Count(b=>b.Winner<0),
                w.Battles.Count(b=>b.Performances.Any(p=>p.Student==w.PlayerId)),w.Diary.Entries.Count(e=>e.BattleWeek.HasValue),
                r.Background!,r.InitialSkills,r.FinalSkills,w.Player.Talent,checkpoints,switchPolicy == null ? null : $"{switchWeek}:{switchPolicy}",personal.Sum(p=>p.Points),
                personal.Sum(p=>p.Damage),personal.Sum(p=>p.Supports),w.Player.Wins));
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

static void ReadForward(WorldState w)
{
    var d = w.Diary;
    d.OmitReadings(false);
    while (d.Unread != null)
    {
        d.OpenForwardEntry();
        if (d.Awaiting == d.ReadCount) return;
        d.MarkRead();
        d.OmitReadings(false);
    }
    if (w.Pending != null) d.OpenSeparateChoice(w.ChoiceStops);
}

static void WriteDiary(string path, WorldState w, string policy)
{
    using var file = new StreamWriter(path, false, new UTF8Encoding(false));
    file.WriteLine($"# {w.Record!.Name}の生活手帳　{w.Record.Role}");
    file.WriteLine($"\n{w.Record.School}　／　seed {w.Seed}　／　方針 {policy}　／　156週・{w.Diary.Entries.Count}件");
    if(w.Record.Background is {} bio)
    {
        file.WriteLine($"\n出自　{bio.Origin}　{bio.Birth}　／　入学時 {bio.EntryAlignment}　→　卒業時 {bio.Alignment}");
        foreach(var m in bio.Memories) file.WriteLine($"\n入学前　{m.Title}　{m.Action}");
    }
    foreach (var e in w.Diary.Entries)
    {
        file.WriteLine($"\n## {e.Date}　{e.Title}\n\n{e.Category}　／　{e.Cast}");
        if (e.Past.Length > 0) file.WriteLine($"\n{e.Past}");
        file.WriteLine($"\n{e.Body}");
        if (e.Dialogue.Length > 0) file.WriteLine($"\n> {e.Dialogue}");
        if (e.Answer.Length > 0) file.WriteLine($"\n選択　{e.Answer}");
        file.WriteLine($"\n{e.Result}");
        foreach (var change in e.Changes) file.WriteLine($"\n- {change.Describe()}　／　{change.Cause}");
    }
    file.WriteLine($"\n## 卒業\n\n{w.Record.School}を卒業。最終所属は{w.Record.Organization}。");
}

static string Csv(IEnumerable<Report> rows)
{
    var text = new StringBuilder("seed,policy,world,role,weeks,dated,contacts,organization,rank,matches,battles,injuries,ending,heroId,");
    text.Append(string.Join(",", Catalog.Campus.Skills) + ",eventCount,dedicatedScreens,choiceStops,emptyWeeks,draws,appearances,battleFollowups,origin,birth,entryAlignment,alignment,battlePoints,damage,supports,wins,");
    text.Append("policyChange,");
    text.AppendLine(string.Join(",",new[]{"初期","最終","適性"}.SelectMany(prefix=>Catalog.Campus.Skills.Select(skill=>prefix+skill))));
    foreach (var r in rows)
    {
        object?[] fields = [r.Seed, r.Policy, r.World, r.Role, r.Weeks, r.Dated, r.Contacts, r.Organization,
            r.Rank, r.Matches, r.Battles, r.Injuries, r.Ending, r.HeroId, ..r.Growth.Cast<object>(), r.EventCount,
            r.DedicatedScreens, r.ChoiceStops, r.EmptyWeeks, r.Draws, r.Appearances, r.BattleFollowups, r.Background.Origin,r.Background.Birth,r.Background.EntryAlignment,r.Background.Alignment,
            r.BattlePoints,r.Damage,r.Supports,r.Wins,r.PolicyChange,..r.InitialSkills.Cast<object>(),..r.FinalSkills.Cast<object>(),..r.Talent.Cast<object>()];
        text.AppendLine(string.Join(",", fields.Select(v => "\"" + Convert.ToString(v, CultureInfo.InvariantCulture)?.Replace("\"", "\"\"") + "\"")));
    }
    return text.ToString();
}
record Report(int Seed, string Policy, string World, string Role, int Weeks, double[] Growth, bool Dated,
    int Contacts, string Organization, string Rank, int Matches, int Battles, int Injuries, string Ending, int? HeroId,
    int EventCount, Dictionary<string, int> Categories, int DedicatedScreens, int ChoiceStops, int EmptyWeeks, int Draws, int Appearances, int BattleFollowups, PublicBackground Background,double[] InitialSkills,double[] FinalSkills,double[] Talent,List<GrowthCheckpoint> Checkpoints,string? PolicyChange,
    double BattlePoints,int Damage,int Supports,int Wins);
