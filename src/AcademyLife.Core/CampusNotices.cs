namespace AcademyLife.Core;

public record MatchNotice(int Week, string Date, string Name, string Reason, string Attendance, string Format)
{
    public override string ToString() => $"{Date}　{Name}　{Format}\n{Reason}　{Attendance}";
}

public sealed partial class Campaign
{
    public string IncidentRole => Role switch
    {
        "主人公" => "集会の中心人物", "友人" => "中心人物の友人", _ => "一般生徒"
    };
    static string Term(int week) => $"{(week - 1) / Rules.YearPeriods + 1}年 第{(week - 1) % Rules.YearPeriods + 1}期";
    static string PurposeOfClass(int week) => week == 1 ? "入学後の合同授業で実力と連携を確認します。" :
        "合同授業で前回からの成長とチームの連携を確かめます。";

    // The calendar is public. It never draws teams or predicts which classmates will be hurt.
    public MatchNotice? NextMatch()
    {
        if (State.Phase is LifePhase.出生 or LifePhase.エピローグ) return null;
        int week = World.Weeks == 0 ? 1 : (World.Weeks / Rules.MatchInterval + 1) * Rules.MatchInterval;
        if (week > Rules.SchoolPeriods) return null;
        string participation = Player.Recovery > week - World.Weeks ? "療養のため欠席予定" : "授業の一員として参加予定";
        return new(week, Term(week), "学内合同模擬戦", PurposeOfClass(week), participation, "最大4対4");
    }

    void PreviewBattle()
    {
        if (World.StagedBattle is not { } request) return;
        string purpose = request.Match ? "あなたも授業の一環で、青組の一員として参加します。" :
            State.Rounds switch
            {
                1 => "避難する生徒と救護班が通れるよう、入口を守ります。",
                2 => "議事録の原本を持つ書記を資料室に通します。",
                _ => "投票箱を運ぶ開票委員の通路を確保します。"
            };
        var match = new StoryMatch(
            request.Teams[0].Select(i => World.Students[i].Name).ToArray(),
            request.Teams[1].Select(i => World.Students[i].Name).ToArray(), request.Match, request.Reason, purpose,
            "相手全員のHPがゼロで勝利。60秒後は残存人数、同数なら合計HPで判定。",
            request.Match ? "授業のため負傷はありません。" : "負傷すると療養で次の活動を休む場合があります。");
        Narrate("battle.preview", facts: new()
        {
            ["sceneTitle"] = (request.Match ? "模擬戦" : "実戦") + "　" + request.Event,
            ["reason"] = match.Reason, ["purpose"] = purpose, ["rules"] = match.Rules, ["risk"] = match.Risk,
            ["allies"] = string.Join("、", match.Allies), ["rivals"] = string.Join("、", match.Rivals)
        }, match: match);
    }

    public string Restriction(Intervention route)
    {
        if (route.Id == "field")
        {
            if (Player.Recovery > 0) return "療養中のため、実戦に出られません";
            if (!World.Students.Any(s => s.Id != Player.Id && s.Recovery == 0)) return "参加できる生徒が足りません";
        }
        if (route.Id == "accord" && Read(Player, "trust") < 8) return "両派をつなぐには、仲間との信頼が不足しています";
        if (Available(route)) return "";
        return route.Id switch
        {
            "field" => "防衛班に加わるには戦闘の訓練が不足しています",
            "rescue" => "搬送を任せられるだけの体力が必要です",
            "evidence" => "記録を照合する知識と調査経験が不足しています",
            "calm" => "混乱した人の相談を受けるには精神面の訓練が必要です",
            "accord" => "両派を招く交渉力や、説得の材料が不足しています",
            _ => "今は選べません"
        };
    }

    string[] PublicNotes(string id, Dictionary<string, StoryActor> cast)
    {
        if (id == "coup.omen") return [Incident.Briefings[Player.Organization], Incident.Cause];
        if (id is not ("coup.outbreak" or "coup.decision" or "coup.result" or "coup.resolution" or "coup.prevented")) return [];
        if (World.Story.Stage == 3) return [World.Story.Ending, IncidentPrompt];
        var contacts = State.Stories.Where(e => e.Context.Id is "char.crisis" or "char.dispute")
            .Select(e => e.Context.Cast["peer"]);
        string sides = string.Join("　", new[] { "close", "buddy" }.Where(cast.ContainsKey)
            .Select(k => cast[k]).Concat(contacts).DistinctBy(a => a.Id)
            .Select(a => $"{(a.Id == State.Buddy ? "バディ" : "友人")} {a.Name}・{Stance(a.Id)}"));
        if (id == "coup.result") return [sides];
        string representative(string role, string org) => cast.TryGetValue(role, out var a) ? $"{org}（{a.Name}）" : org;
        return
        [
            Incident.Cause,
            representative("council", "生徒会") + "　" + Incident.CouncilClaim,
            representative("discipline", "風紀委員会") + "　" + Incident.DisciplineClaim,
            Incident.Impact,
            $"あなた　{Org(Player)}・{IncidentRole}　周囲は{Stance(Player.Id)}が中心",
            sides
        ];
    }

    // Only the visible prefix is public. A queued resolution must not show up while a
    // classmate is still discussing the battle, even if the simulation has resolved it.
    public const string IncidentHistoryHeading = "これまでの経過";
    public IEnumerable<string> IncidentNotes()
    {
        var visible = State.Stories.Take(State.StoryIndex + 1)
            .Where((e, i) => e.Context.Id.StartsWith("coup.", StringComparison.Ordinal) ||
                i < State.StoryIndex && e.Context.Id is ("char.crisis" or "char.dispute" or "char.truce")).ToList();
        if (visible.Count == 0) yield break;
        var latest = visible[^1];
        var first = visible.FirstOrDefault(e => e.Context.Id == "coup.outbreak");
        var decision = visible.LastOrDefault(e => e.Context.Id == "coup.decision");
        var resolution = visible.LastOrDefault(e => e.Context.Id is "coup.resolution" or "coup.prevented");
        yield return first == null ? "学園自治を巡る協議" : Incident.Name;
        if (first == null && visible.LastOrDefault(e => e.Context.Id == "coup.omen") is { } omen)
            foreach (string item in omen.Context.Notes) yield return item;
        if (first != null)
        {
            if (resolution != null) yield return "発生時の状況";
            foreach (string item in first.Context.Notes.Take(5)) yield return item;
            var now = visible.Last(e => e.Context.Id is "coup.outbreak" or "coup.decision" or "coup.result").Context;
            if (now.Notes.Length > 0) yield return now.Notes[^1];
            if (first.Context.Cast.TryGetValue("hero", out var hero) && hero.Id != Player.Id)
                yield return $"集会の中心人物　{hero.Name}";
        }
        if (resolution != null)
            foreach (string item in resolution.Context.Notes) yield return item;
        if (resolution == null && decision == latest && decision.Context.Answer == "")
        {
            yield return "今回の課題　" + decision.Summary;
            foreach (var o in decision.Context.Choices)
                yield return $"{o.Label}　{(o.Enabled ? o.Hint : o.Condition)}";
        }
        yield return IncidentHistoryHeading;
        foreach (var e in visible)
        {
            var c = e.Context;
            string entry = e.Summary;
            if (c.Id == "coup.decision" && c.Answer != "")
                entry = "選んだ行動　" + c.Choices.FirstOrDefault(o => o.Id == c.Answer)?.Label;
            var date = c.Period == Rules.BirthPeriods ? "入学式" : Term(Math.Max(1, c.Period - Rules.BirthPeriods));
            yield return date + "　" + entry;
        }
    }
}

