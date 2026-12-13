using AcademyLife.Core;
using Raylib_cs;
using static AcademyLife.Client.Paper;

namespace AcademyLife.Client;

internal sealed partial class JournalApp
{
    void Abilities()
    {
        var p = W.Player;
        Panel(30, 163, 1220, 440);
        ui.Text($"{p.Name}の学生証", 55, 185, 29);
        if(ui.Button("人物紹介",1020,181,190,42)) { browseProfile=true; subScroll=0; clock.Reset(); }
        ui.Text($"{p.Gender}　{C.Appearances[p.Appearance]}　{C.Origins[p.Origin]}　認知度 {p.Fame:0}　／　体調による成長効率 {WeeklyGrowth.Condition(p):0%}（健康 {p.Health:0}・疲労 {p.Fatigue:0}・負傷 {p.Recovery}週）", 55, 234, 18, Muted);
        for (int side = 0; side < 2; side++)
        {
            int x = 56 + 600 * side;
            ui.Text(side == 0 ? "基礎能力" : "戦闘能力", x, 281, 24, Teal);
            foreach (var (label, left) in new[] { ("能力", 0), ("入学", 71), ("現在", 119), ("累計", 165),
                ("前週", 218), ("適性", 269), ("域補正", 322), ("用途", 378) })
                ui.Text(label, x + left, 316, 14, Muted);
            for (int k = 0; k < 8; k++)
            {
                int i = k + 8 * side, y = 346 + k * 30;
                double last = W.Reports.LastOrDefault()?.Totals.FirstOrDefault(c => c.Field == C.Skills[i])?.Delta ?? 0;
                ui.Text(C.Skills[i], x, y, 16);
                ui.Text($"{W.InitialSkills[i]:0.0}", x + 71, y, 15);
                ui.Text($"{p.Skills[i]:0.0}", x + 119, y, 15);
                ui.Text(StatChange.Signed(p.Skills[i] - W.InitialSkills[i]), x + 165, y, 15, Teal);
                ui.Text(W.Reports.Count > 0 ? StatChange.Signed(last) : "—", x + 218, y, 15);
                ui.Text($"×{p.Talent[i]:0.00}", x + 269, y, 15);
                ui.Text($"{WeeklyGrowth.Band(p.Skills[i]):0%}", x + 322, y, 15);
                ui.Text(SkillNotes[i], x + 378, y, 14, Muted);
            }
        }
    }

    void Facilities()
    {
        Panel(30, 164, 700, 438);
        Panel(748, 164, 502, 438);
        ui.Text(C.Academies[W.Player.School].Name, 55, 190, 28);
        ui.Text("放課後の施設観察", 55, 236, 17, Muted);
        // A plan view of the campus. Clicking a room only selects its observation panel.
        Box(72, 303, 608, 262, Mint);
        Box(85, 416, 580, 26, White);
        for (int i = 0; i < C.Facilities.Length; i++)
        {
            int x = 92 + (i % 4) * 144, y = i < 4 ? 332 : 467;
            Box(x + 7, y - 10, 111, 11, i == facility ? Gold : Line);
            if (ui.Button(C.Facilities[i], x, y, 127, 71, i == facility)) { facility = i; scroll = 0; }
        }
        ui.Text(C.Academies[W.Player.School].Culture, 55, 578, 16, Muted);
        ui.Text(C.Facilities[facility], 773, 193, 29);
        string[] actions = ["授業・自主学習", "調べもの・読書", "個人練習・競技", "食事・学生交流", "委員会・部活動", "趣味・休息", "休養・回復"];
        ui.Text(actions[facility], 773, 239, 18, Teal);
        Rule(773, 286, 450);
        var visitors = W.Active.Where(s => s.Facility == facility && s.VisitingSchool == W.Player.School).ToArray();
        ui.Text($"滞在学生　{visitors.Length}人", 773, 309, 21);
        ui.Lines(visitors.Select(s => $"{s.Grade}年　{s.Name}　{C.Organizations[s.Organization]}"),
            773, 358, 448, 9, ref scroll);
    }

    void Relationships()
    {
        var p = W.Player;
        Panel(30, 163, 715, 440);
        Panel(763, 163, 487, 440);
        ui.Text("交友名簿", 54, 189, 28);
        ui.Text("感情値は自分から相手への気持ちです。", 54, 237, 17, Muted);
        var people = W.Relations.Values.Where(r => r.From == p.Id)
            .OrderByDescending(r => p.Partner == r.To).ThenByDescending(r => r.LastWeek).ThenByDescending(r => r.Trust);
        IEnumerable<string> Known()
        {
            foreach (var r in people)
            {
                var other = W.Students[r.To];
                string tag = other.Graduated ? "卒業生" : $"{other.Grade}年";
                yield return $"{other.Name}　{tag}　{(p.Partner == r.To ? "交際中" : "")}　交流 {r.Meetings}回";
                yield return $"　信頼 {r.Trust:0}　恋愛 {r.Love:0}　敵意 {r.Hostility:0}　嫌悪 {r.Dislike:0}";
            }
        }
        ui.Lines(Known(), 54, 286, 658, 12, ref scroll);
        ui.Text("交流履歴", 785, 189, 28);
        ui.Lines(W.SocialHistory.AsEnumerable().Reverse().Select(LogLine).DefaultIfEmpty("新しい記録はまだありません。"),
            785, 249, 440, 13, ref subScroll);
    }

    void Battles()
    {
        Panel(30, 163, 1220, 440);
        ui.Text("出場した試合・戦闘", 55, 187, 28);
        IEnumerable<string> Entries()
        {
            foreach (var b in W.Battles.AsEnumerable().Reverse().Where(b => b.Request.Teams.Any(t => t.Contains(W.PlayerId))))
            {
                yield return $"通算{b.Request.Week}週　{b.Request.Event}　{b.Outcome}";
                for (int t = 0; t < 2; t++)
                {
                    yield return t == 0 ? "青組" : "紅組";
                    foreach (var id in b.Request.Teams[t])
                    {
                        var p = b.Performances.First(x => x.Student == id);
                        string injury = p.Recovery switch { 0 => "負傷なし", 1 => "軽傷", 3 => "中傷", _ => "重傷" };
                        yield return $"　{W.Students[id].Name}　{p.Used}　実績 {p.Points:0}　{injury}（回復 {p.Recovery}週）";
                        if (b.Seconds > 0)
                        {
                            yield return $"　与ダメージ {p.Damage}／被ダメージ {p.Received}　攻撃 {p.Attacks}・命中 {p.Hits}・撃破 {p.Knockouts}・支援 {p.Supports}";
                            yield return $"　生存 {p.Survival:0.0}秒　服従 {p.Obeyed}・不服従 {p.Declined}";
                            foreach (var change in b.Changes.GetValueOrDefault(id) ?? [])
                                yield return $"　{change.Describe()}　／　{change.Cause}";
                        }
                    }
                }
                if (b.Seconds == 0 && W.Diary.Entries.FirstOrDefault(e => e.Week == b.Request.Week && e.Id is "score-win" or "score-loss") is { } legacy)
                    foreach (var change in legacy.Changes.Where(c => c.Field == "信頼")) yield return change.Describe();
                yield return "";
            }
        }
        ui.Lines(Entries().DefaultIfEmpty("出場すると編成・勝敗・実績が記録されます。"), 55, 251, 1160, 13, ref scroll);
    }

    void DebugView()
    {
        Panel(30, 163, 1220, 440);
        ui.Text("デバッグ / 世界全体", 55, 188, 28);
        string Person(int? id) => id is int i ? W.Students[i].Name + $" (#{i})" : "未決定";
        var s = W.Story;
        IEnumerable<string> Rows()
        {
            yield return $"seed {W.Seed}　乱数状態 {W.Random.State:X16}　{W.Definition.Name}　段階 {s.Stage} / {W.Definition.Nodes.Length}";
            yield return $"主人公 {Person(s.Hero)}　友人 {Person(s.Friend)}　結末 {s.Ending}";
            yield return $"在校 {W.Active.Count()}人　登録 {W.Students.Count}人　有向関係 {W.Relations.Count}件　対校戦 {W.Battles.Count}件　学校間関係 {W.SchoolRelations}";
            foreach (var e in s.History) yield return LogLine(e);
            foreach (var t in W.Students)
                yield return $"#{t.Id}　{t.Name}　{C.Academies[t.School].Name}　{(t.Graduated ? "卒業" : t.Grade + "年")}　{t.Candidate}候補　{C.Organizations[t.Organization]}　{Rank(t)}　関与 {t.Involvement}";
        }
        ui.Lines(Rows(), 55, 250, 1160, 13, ref scroll);
    }

    void Album()
    {
        Header("卒業アルバム");
        if (ui.Button("表紙へ", 1100, 108, 150)) screen = "表紙";
        Panel(100, 171, 1080, 470);
        ui.Text($"卒業の記録　{albums.Count}冊", 132, 202, 27);
        if (albums.Count == 0) ui.Text("卒業すると、ここに3年間の手帳が加わります。", 132, 280, 21, Muted);
        for (int i = 0; i < 5 && albumPage * 5 + i < albums.Count; i++)
        {
            var r = albums[albumPage * 5 + i];
            if (ui.Button($"{r.Name}　／　{r.School}　／　{r.Role}", 132, 263 + i * 53, 1008, 44))
            { record = r; reveal = false; scroll = 0; status = ""; screen = "卒業"; }
        }
        if (ui.Button("前の頁", 132, 563, 132, enabled: albumPage > 0)) albumPage--;
        if (ui.Button("次の頁", 284, 563, 132, enabled: (albumPage + 1) * 5 < albums.Count)) albumPage++;
    }

    void Epilogue()
    {
        var r = record!;
        Header("卒業の記録");
        if (ui.Button("アルバムへ", 1070, 100, 180))
        { albums = storage.Album().ToList(); albumPage = 0; screen = "アルバム"; }
        Panel(30, 163, 1220, 496);
        ui.Text($"{r.Name}　卒業", 55, 188, 32);
        if (ui.Button(reveal ? "真相を閉じる" : "世界の真相を読む", 964, 187, 249))
        { reveal = !reveal; scroll = 0; }
        IEnumerable<string> Pages()
        {
            if (reveal) yield return $"世界の真相　{r.World}　／　{r.Ending}";
            yield return $"{r.School}で過ごした{r.Weeks}週　最終配役：{r.Role}";
            yield return r.Role switch {
                "主人公" => "卒業の日、あの出来事を語る仲間の輪の中心に、あなたがいた。",
                "友人" => "卒業の日、一緒にあの出来事を乗り越えた友人と、最後の校門を出た。",
                _ => "卒業の日、手帳に残った日々を読み返した。学園には、あなたにしか知らない物語もある。"
            };
            yield return $"入学時　{r.InitialConditions}";
            if(r.Background is {} bio)
            {
                yield return $"出自　{bio.Origin}　{bio.Description}";
                if(bio.Birth!=null) yield return $"{bio.Birth}　{bio.BirthDescription}";
                yield return $"アライメント　入学時 {bio.EntryAlignment}　→　卒業時 {bio.Alignment}";
                yield return "特性　"+string.Join("・",bio.Traits);
                foreach(var m in bio.Memories) yield return $"入学前　{m.Title}　{m.Action}";
            }
            if (r.Memories is { Count: > 0 } memories)
            {
                foreach (var e in memories)
                {
                    yield return "";
                    yield return $"{e.Date}　{e.Title}　／　{e.Cast}";
                    yield return e.Body;
                    if (e.Dialogue.Length > 0) yield return e.Dialogue;
                    if (e.Answer.Length > 0) yield return "選んだこと　" + e.Answer;
                    yield return e.Result;
                    foreach (var change in e.Changes) yield return $"{change.Describe()}　／　{change.Cause}";
                }
                yield return "";
            }
            yield return $"卒業時　{r.Organization}　{(r.Organization == "無所属" ? "—" : r.Rank)}　交際相手：{r.Partner}";
            yield return $"親しい友人　{(r.Friends.Length > 0 ? r.Friends : "なし")}";
            yield return "能力の歩み";
            for (int i = 0; i < 16; i += 4)
                yield return string.Join("　", Enumerable.Range(i, 4).Select(k => $"{C.Skills[k]} {r.InitialSkills[k]:0}→{r.FinalSkills[k]:0}"));
            yield return "3年間の出来事";
            foreach (var e in r.Events) yield return LogLine(e);
        }
        ui.Lines(Pages(), 55, 254, 1160, 14, ref scroll);
    }
}
