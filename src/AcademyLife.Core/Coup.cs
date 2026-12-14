namespace AcademyLife.Core;

public record Intervention(string Id, string Name, int Stat, int Focus, int Org, string Effect, int Threshold, string[] Accounts)
{
    public string Hint { get; init; } = "";
}
public record AffiliationAction(string Route, string Name, string Result);
public record CoupDefinition(string Id, string Name, int[] OrgWeights, int[] TensionRange, int Outbreak,
    int Prevention, int RoundInterval, int DecisionRounds, int Reform, int Control, int Takeover,
    string[] Organizations, string[] Briefings, Intervention[] Routes, string[] Endings)
{
    public AffiliationAction[] AffiliationActions { get; init; } = [];
    public required string Cause { get; init; }
    public required string CouncilClaim { get; init; }
    public required string DisciplineClaim { get; init; }
    public required string Impact { get; init; }
    public string[] Dilemmas { get; init; } = [];
    public string[] Aftermath { get; init; } = [];
}
public static class Coup
{
    public static readonly CoupDefinition Definition = Catalog.Read<CoupDefinition>("coup");
}
public record InterventionRecord(int Period, string Route, double Score, string Result);
public sealed partial class CampaignState
{
    public bool Forced { get; set; }
    public int CrisisAt { get; set; }
    public double Tension { get; set; }
    public double Accord { get; set; }
    public double Evidence { get; set; }
    public double Control { get; set; }
    public bool Encountered { get; set; }
    public bool Deciding { get; set; }
    public int Rounds { get; set; }
    public int NextDecision { get; set; }
    public int[] Stances { get; set; } = [];
    public List<InterventionRecord> Interventions { get; init; } = [];
    public string PersonalEnding { get; set; } = "";
    public string LastConsequence { get; set; } = "";
}
public sealed partial class Campaign
{
    static CoupDefinition Incident => Coup.Definition;
    AffiliationAction Affiliation => Incident.AffiliationActions[Player.Organization];
    public string RouteName(Intervention route) => route.Id == Affiliation.Route ? Affiliation.Name : route.Name;
    public string RouteHint(Intervention route) => route.Hint;
    public string IncidentPrompt
    {
        get
        {
            if (World.Story.Stage == 3) return Incident.Aftermath[Array.IndexOf(Incident.Endings, World.Story.Ending)];
            if (World.Story.Stage == 1) return Incident.Briefings[Player.Organization];
            if (World.Story.Stage != 2) return "";
            if (!State.Deciding) return State.LastConsequence;
            string dilemma = Incident.Dilemmas[Math.Min(State.Rounds, Incident.Dilemmas.Length - 1)];
            return State.LastConsequence + dilemma;
        }
    }

    void RecordIncident(string text)
    {
        World.Story.History.Add(new(World.Weeks, text));
        Log(text);
    }
    void RollIncident(bool force, IEnumerable<string>? encountered)
    {
        if (force && encountered?.Contains(Incident.Id) != true) throw new ArgumentException("遭遇済みの事件を指定してください。");
        State.Forced = force;
        State.CrisisAt = Math.Clamp(Rules.CrisisPeriod + R.Index(3) - 1, Rules.OmenPeriod + 1, Rules.SchoolPeriods - 2);
        State.Tension = Incident.TensionRange[0] + R.Index(Incident.TensionRange[1] - Incident.TensionRange[0] + 1);
    }
    void ProgressIncident()
    {
        if (World.Story.Stage == 0 && World.Weeks >= Rules.OmenPeriod)
        {
            World.Story.Stage = 1;
            State.Stances = World.Students.Select(s => s.Organization == 2 && s.Profile.Good < 15 ? 1 :
                s.Organization == 1 || s.Discipline > 60 ? -1 : 0).ToArray();
            foreach (var student in World.Students)
            {
                State.Growth[student.Id].Events.Add("omen");
                Learn(student);
            }
            Highlight("前兆　自治会議の紛糾", Incident.Briefings[Player.Organization]);
            Narrate("coup.omen");
        }
        if (World.Story.Stage is 1 or 2)
        {
            var actor = R.Pick(World.Students.Where(s => s.Id != Player.Id).ToArray());
            ActOnIncident(actor);
        }
        if (World.Story.Stage == 1 && World.Weeks >= State.CrisisAt - (State.Tension > 58 ? 1 : 0))
        {
            Snapshot();
            State.Phase = LifePhase.重大シナリオ;
            FindBuddy();
            var cast = World.Students.OrderByDescending(s => R.Unit() * 35 + s.Ambition * .17 +
                (s.Organization is 1 or 2 ? 10 : 0) + s.Service + s.Skills[7] * .17).ToList();
            World.Story.Hero = cast[0].Id;
            World.Story.Friend = cast.Skip(1).MaxBy(s => (World.FindRelation(cast[0].Id, s.Id)?.Trust ?? 0) +
                (s.Organization == cast[0].Organization ? 4 : 0))!.Id;
            World.Story.Roles.Add(new(World.Weeks, World.Story.Hero, World.Story.Friend));
            // A well-connected student can help settle a close vote before the takeover.
            double mediation = State.Accord + Read(Player, "trust") * .25 + Player.Service * .3 + Growth.Bonus("accord");
            if (!State.Forced && (State.Tension < Incident.Outbreak ||
                mediation >= Incident.Prevention && State.Tension < Incident.Outbreak + 4))
                ResolveWorld(0);
            else
            {
                State.Encountered = true;
                State.Achievements.Add("自治の岐路");
                if (World.Story.Hero == Player.Id) State.Achievements.Add("事件の中心人物");
                World.Story.Stage = 2;
                State.NextDecision = World.Weeks;
                foreach (var student in World.Students)
                {
                    State.Growth[student.Id].Events.Add("outbreak");
                    Learn(student);
                }
                string side = Stance(Player.Id);
                Highlight(Incident.Name, $"{cast[0].Name}が臨時集会に姿を現した。あなたの周囲には{side}が集まっている。");
                Narrate("coup.outbreak");
                CharacterCrisis();
            }
        }
        if (World.Story.Stage == 2 && World.Weeks >= State.NextDecision)
        {
            // The leads and buddy pursue their own causes even when the player abstains.
            int lead = State.Rounds % 2 == 0 ? World.Story.Hero!.Value : World.Story.Friend!.Value;
            if (lead != Player.Id) ActOnIncident(World.Students[lead]);
            if (State.Buddy is int buddy && buddy != lead) ActOnIncident(World.Students[buddy]);
            State.Deciding = true;
            RecordIncident(IncidentPrompt);
            if (World.StagedBattle == null) Narrate("coup.decision");
        }
        if (World.Weeks >= Rules.SchoolPeriods && !PendingAction) Graduate();
    }

    void ActOnIncident(Student actor)
    {
        if (actor.Recovery > 0) return;
        var training = State.Growth[actor.Id];
        double influence = 1.2 + actor.Ambition / 40.0;
        string action;
        switch (State.Stances[actor.Id])
        {
            case 1:
                State.Tension += influence;
                action = "が非常権限への支持を集めた。";
                break;
            case -1:
                State.Tension -= influence * .3;
                State.Control += influence * .7;
                action = "が評議会の継続を訴えた。";
                break;
            default:
                if (training.Focus == 2)
                {
                    State.Evidence += (actor.Skills[0] + training.Bonus("evidence")) / 42;
                    action = "が会議記録の不備を突き止めた。";
                }
                else
                {
                    State.Accord += (actor.Skills[6] + training.Bonus("accord")) / 45;
                    action = "が双方に話し合いを求めた。";
                }
                State.Tension += .7;
                break;
        }
        RecordIncident(actor.Name + action);
    }
    public string Stance(int id) => State.Stances.Length == 0 ? "未表明" :
        State.Stances[id] switch { 1 => "改革強硬派", -1 => "現体制支持派", _ => "仲介派" };
    public string Role => World.Story.Hero == Player.Id ? "主人公" : World.Story.Friend == Player.Id ? "友人" : "モブ";
    public double RouteScore(Intervention route)
    {
        if (route.Stat < 0) return 0;
        double backing = 0;
        if (State.Buddy is int b && World.Students[b].Recovery == 0)
            backing = World.Students[b].Skills[route.Stat] / 12;
        double contacts = route.Id == "accord"
            ? Read(Player, "trust") * .48 + Math.Min(10, State.Evidence * .4) + Growth.Bonus("calm") * .5 : 0;
        double affiliation = route.Id == Affiliation.Route ? 8 : Player.Organization == route.Org ? 5 : 0;
        return Player.Skills[route.Stat] + Growth.Bonus(route.Effect) + affiliation + backing + contacts
            + Math.Min(7, Growth.Practice[route.Focus] * .45);
    }
    public bool Available(Intervention route) => RouteScore(route) >= route.Threshold &&
        (route.Id != "field" || Player.Recovery == 0 && World.Students.Any(s => s.Id != Player.Id && s.Recovery == 0))
        && (route.Id != "accord" || Read(Player, "trust") >= 8);
    public void Intervene(string id)
    {
        var route = Incident.Routes.First(r => r.Id == id);
        if (State.CurrentStory != null || !State.Deciding || World.StagedBattle != null || !Available(route)) throw new InvalidOperationException("介入条件を確認してください。");
        RememberAnswer("coup.decision", id, "");
        State.Deciding = false;
        State.Rounds++;
        double score = RouteScore(route);
        string account = route.Accounts[Math.Min(State.Rounds - 1, route.Accounts.Length - 1)];
        if (route.Id == Affiliation.Route && State.Interventions.All(i => i.Route != route.Id))
            account += Affiliation.Result;
        State.Interventions.Add(new(World.Weeks, id, score, account));
        State.NextDecision = World.Weeks + Incident.RoundInterval;
        RecordIncident(RouteName(route) + "　" + account);
        if (id != "observe")
        {
            Player.Involvement++;
            int collaborator = State.Buddy ?? (World.Story.Hero == Player.Id ? World.Story.Friend!.Value : World.Story.Hero!.Value);
            if (id == "accord")
                collaborator = World.Relations.Values.Where(r => r.From == Player.Id).MaxBy(r => r.Trust)!.To;
            var ally = World.Students[collaborator];
            Share(Player, ally, "事件への協力", 3);
            Growth.Events.Add(id);
        }
        double gain = 6 + score / 7;
        switch (id)
        {
            case "field":
                ArrangeBattle(false);
                Narrate("coup.field");
                PreviewBattle();
                return;
            case "evidence":
                State.Evidence += gain;
                State.Tension -= 3;
                State.LastConsequence = "照合の成果で交渉が有利になった。";
                break;
            case "rescue":
                State.Control += gain;
                State.Accord += 3;
                foreach (var s in World.Students.Where(s => s.Recovery > 0))
                {
                    s.Recovery--;
                    s.Health = Math.Min(100, s.Health + 4);
                }
                State.LastConsequence = "救護所が開き、議会の活動が戻った。";
                break;
            case "accord":
                State.Accord += gain;
                State.Tension -= 5;
                var delegateStudent = World.Students.Where(s => s.Id != Player.Id && State.Stances[s.Id] == 1)
                    .MaxBy(s => World.FindRelation(s.Id, Player.Id)?.Trust ?? 0);
                if (delegateStudent != null)
                {
                    State.Stances[delegateStudent.Id] = 0;
                    Share(Player, delegateStudent, "強硬派との合意", 2);
                }
                State.LastConsequence = delegateStudent == null ? "双方の代表が対話を再開した。" : delegateStudent.Name + "が仲介に転じた。";
                break;
            case "calm":
                State.Accord += gain * .8;
                State.Control += gain * .3;
                Player.Fatigue = Math.Max(0, Player.Fatigue - 18);
                if (State.Buddy is int b) World.Students[b].Fatigue = Math.Max(0, World.Students[b].Fatigue - 18);
                State.LastConsequence = "相談当番を分け合い、疲労が和らいだ。";
                break;
            case "observe":
                State.LastConsequence = "当事者の自主交渉が続く。";
                break;
        }
        if (id is not "observe") State.Achievements.Add("非戦闘の介入");
        if (id == "evidence") State.Achievements.Add("記録の証人");
        if (id == "accord") State.Achievements.Add("交渉の席");
        Learn(Player);
        AfterIntervention();
    }
    void ApplyFieldResult(BattleResult result, Performance own)
    {
        if (result.Winner == 0)
        {
            State.Control += 16 + own.Points * .08;
            State.Achievements.Add("評議場の守り手");
        }
        else State.Tension += result.Winner == 1 ? 12 : 3;
        int injuries = result.Performances.Count(p => result.Request.Teams[0].Contains(p.Student) && p.Recovery > 0);
        State.Control -= injuries * 2;
        State.LastConsequence = result.Winner switch
        {
            0 => "議会側が通路を確保した。",
            1 => "通路を失い、非常権限を求める声が強まった。",
            _ => "通路の管理をめぐる緊張が続く。"
        };
        string report = State.LastConsequence + $"味方の負傷は{injuries}人。";
        Highlight("評議場からの報告", result.Outcome + "。" + report);
        AfterIntervention(result, report);
    }
    void AfterIntervention(BattleResult? battle = null, string? report = null)
    {
        var latest = State.Interventions[^1];
        State.Interventions[^1] = latest with { Result = latest.Result + State.LastConsequence };
        RecordIncident(State.LastConsequence);
        report ??= State.Interventions[^1].Result;
        RememberAnswer("coup.decision", latest.Route, report);
        Narrate("coup.result", facts: new() { ["result"] = report }, battle: battle);
        if (latest.Route != "field" && latest.Route != "observe")
            Highlight(RouteName(Incident.Routes.First(r => r.Id == latest.Route)), latest.Result + State.LastConsequence);
        if (State.Rounds >= Incident.DecisionRounds || World.Weeks >= Rules.SchoolPeriods) ResolveIncident();
        if (World.Weeks >= Rules.SchoolPeriods && !PendingAction) Graduate();
    }
    void ResolveIncident()
    {
        int outcome = State.Evidence + State.Accord >= Incident.Reform ? 2 :
            State.Control >= Incident.Control ? 1 : State.Tension >= Incident.Takeover ? 3 : 4;
        ResolveWorld(outcome);
    }
    void ResolveWorld(int outcome)
    {
        World.Story.Stage = 3;
        World.Story.Ending = Incident.Endings[outcome];
        foreach (var link in World.Relations.Values)
        {
            if (State.Stances[link.From] * State.Stances[link.To] != -1) continue;
            if (outcome is 3 or 4) { link.Hostility += 3; link.Dislike += 2; }
            else link.Trust = Math.Min(100, link.Trust + 2);
        }
        Highlight("自治の行方", World.Story.Ending + "。" + Incident.Aftermath[outcome]);
        State.Achievements.Add(World.Story.Ending);
        Narrate(State.Encountered ? "coup.resolution" : "coup.prevented");
    }
    void Graduate()
    {
        if (State.Phase == LifePhase.エピローグ) return;
        if (World.Story.Stage == 2) ResolveIncident();
        AfterStory();
        Snapshot();
        var s = Player;
        var d = Growth;
        State.PersonalEnding = PersonalOutcome(s, d);
        if (Role != "主人公") State.Achievements.Add("自分の道");
        if (d.Arts.Count >= 4) State.Achievements.Add("多彩な学び");
        State.Achievements.Add("卒業の日");
        State.Phase = LifePhase.エピローグ;
        Highlight("卒業", State.PersonalEnding);
        Narrate("graduation");
        Narrate("epilogue");
    }

    string PersonalOutcome(Student s, Development d)
    {
        if (State.Buddy is int b && d.Practice[4] >= 9 && s.Skills[4] >= 58 &&
            World.FindRelation(s.Id, b) is { Trust: >= 32 } from &&
            World.FindRelation(b, s.Id) is { Trust: >= 32 } to)
        {
            string future = from.Love >= 20 && to.Love >= 20 ?
                "と人生を共にする" : "と地域の相談所を開く";
            return World.Students[b].Name + future;
        }
        if (d.Arts.GetValueOrDefault("research") >= 3) return "学園で研究者への道を歩む";
        if (d.FieldBattles > 0 && s.Skills[8] > 67) return "競技・防衛班の教官になる";
        if (d.Arts.GetValueOrDefault("aid") >= 3) return "救護班を率いて後輩を育てる";
        if (s.Skills[1] >= 72 && s.Wins >= 2) return "競技選手として舞台に立つ";
        if (s.Involvement >= 2)
            return s.Organization == 0 ? "有志と学園自治の再建を担う" :
                Catalog.Campus.Organizations[s.Organization] + "で自治の再建を担う";
        return "学園を離れ、平穏な暮らしを築く";
    }
}
