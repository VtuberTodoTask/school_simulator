using AcademyLife.Core;
using Raylib_cs;
using static AcademyLife.Client.Paper;

namespace AcademyLife.Client;

internal sealed partial class JournalApp
{
    readonly CampaignStore store = new(Environment.GetEnvironmentVariable("ACADEMYLIFE_DATA_DIR"));
    Campaign course = null!;
    CampaignState CS => course.State;
    Student P => course.Player;
    Development D => course.Growth;
    static CampaignRules CR => Curriculum.Rules;
    static readonly string[] CourseTabs = ["育成手帳", "全能力", "超常性・技能", "交友・所属", "競技・事件"];
    static string[] Numerals => Curriculum.Ranks;
    string[] unlocked = [], earned = [];
    bool forceCoup;
    int courseTab, chronicleScroll, selectedArt = -1;
    bool showAchievements;
    Graduation[] graduations = [];

    void StartCampaign()
    {
        OpenCampaign(Campaign.Birth(fixedSeed ?? Random.Shared.Next(), name, gender, forceCoup, unlocked));
        CS.ReadKeys.UnionWith(store.ReadKeys());
        store.Save(course);
    }
    void OpenCampaign(Campaign game)
    {
        course = game; screen = "育成"; status = "";
        courseTab = scroll = chronicleScroll = 0;
        selectedArt = -1;
        observedArena = null;
        ResetReader();
        clock.Set(Pace.Manual);
    }
    void ChangeCourse(Action action)
    {
        action();
        status = "";
        chronicleScroll = overviewScroll = 0;
        store.Save(course);
        clock.Reset();
    }
    bool CourseHeader(string title, bool stories = false)
    {
        Header(stories ? Fit(title, 13) : title);
        if (stories && StoryControls()) return true;
        Box(896, 0, 384, 84, Blue);
        if (ui.Button("保存", 906, 22, 96, 40)) { store.Save(course); status = "保存しました。"; }
        if (ui.Button("保存して表紙へ", 1014, 22, 230, 40))
        { store.Save(course); screen = "表紙"; return true; }
        return false;
    }
    static string PeriodLabel(int period)
    {
        int school = period - CR.BirthPeriods;
        if (school < 0) return $"{CR.EntryAge * period / CR.BirthPeriods}歳";
        if (school == 0) return "入学式";
        return $"{(school - 1) / CR.YearPeriods + 1}年生　第{(school - 1) % CR.YearPeriods + 1}期";
    }
    string DateLabel() => PeriodLabel(CS.Period) + (CS.Phase == LifePhase.出生 ? $"　幼少期 {CS.Childhood}/{CR.BirthPeriods}" : "");
    void CampaignDesk()
    {
        if (StoryOverlay()) return;
        SkipStories();
        if (CS.CurrentStory is { } story) { ReadStory(story, CS.SceneIndex, CS.PageIndex); return; }
        if (CS.Phase == LifePhase.エピローグ)
        {
            if (CourseHeader("卒業アルバム　／　" + Fit(P.Name, 18))) return;
            RecordPage(course.Album());
            if (ui.Button("表紙へ", 984, 624, 252, 50, true)) screen = "表紙";
            return;
        }
        if (course.World.StagedBattle != null) { CourseArena(); return; }
        if (CS.ChildhoodChoice != null || CS.Deciding) { CourseChoice(); return; }
        if (CourseHeader("育成手帳　／　" + CS.Phase, stories: true)) return;
        ui.Text(Fit(P.Name, 20) + "　" + DateLabel(), 32, 100, 24);
        ui.Text("現在の重点　" + CR.Focuses[D.Focus].Name, 790, 102, 22, Teal);
        ui.Text($"健康 {P.Health:0}　疲労 {P.Fatigue:0}", 1060, 105, 17, Muted);
        for (int i = 0; i < CR.Focuses.Length; i++)
        {
            int f = i;
            if (ui.Button(CR.Focuses[i].Name, 30 + i * 246, 144, 236, 46, i == D.Focus))
                ChangeCourse(() => course.SetFocus(f));
        }
        for (int i = 0; i < CourseTabs.Length; i++)
            if (ui.Button(CourseTabs[i], 30 + i * 246, 206, 236, 38, i == courseTab)) { courseTab = i; scroll = 0; }
        if (courseTab == 0) Dashboard();
        else if (courseTab == 2) SkillsPage();
        else
        {
            Panel(30, 259, 1220, 340);
            ui.Lines(DetailLines(), 50, 279, 1180, 11, ref scroll, 19);
        }
        Transport("period" + CS.Period, "次の期間", () => ChangeCourse(course.Advance));
    }
    IEnumerable<string> Conditions(Requirement[] rules, int index)
    {
        foreach (var r in rules)
        {
            double value = course.Read(P, r.Key), target = r.Targets[index];
            yield return (value >= target ? "達成 " : "未達 ") + Campaign.Label(r.Key) + $" {value:0.#}/{target:0.#}";
        }
    }
    string GiftLine() => D.Revealed ? $"{D.Gift.Name}　{Numerals[D.Rank]}　／　{D.Gift.Rarity}" : "超常性は幼少期に発覚する";
    Art? NextArt() => Curriculum.Arts.Where(art => D.Arts.GetValueOrDefault(art.Id) < 5)
        .OrderByDescending(art => art.Conditions.Average(condition => Math.Min(1,
            course.Read(P, condition.Key) / condition.Targets[D.Arts.GetValueOrDefault(art.Id)]))).FirstOrDefault();

    void Dashboard()
    {
        Panel(30, 259, 612, 343);
        Panel(655, 259, 595, 343);
        var bg = course.Background;
        ui.Text(bg.Origin + (bg.Birth == null ? "" : "　／　" + bg.Birth), 49, 277, 21, Blue);
        ui.Text(StudentAssessment.Strengths(P), 49, 308, 16, Muted);
        int column = 0;
        var stats = CR.Focuses[D.Focus].Stats;
        int width = 574 / stats.Length;
        foreach (int stat in stats)
        {
            int x = 49 + column++ * width;
            ui.Text($"{C.Skills[stat]} {P.Skills[stat]:0.#}", x, 347, stats.Length == 4 ? 16 : 18);
            ui.Text($"+{CS.Delta[stat]:0.#}", x + width - 47, 348, 15, Teal);
            Box(x, 375, width - 14, 6, Line);
            Box(x, 375, (int)((width - 14) * P.Skills[stat] / 100), 6, Teal);
        }
        ui.Text(GiftLine(), 49, 402, 19, Teal);
        if (D.Revealed)
        {
            string status = D.Rank == 3 ? "最高ランク" : $"次の抽選 {course.Probability(P):0.#%}";
            ui.Text(status, 460, 403, 17, Muted);
            ui.Text(D.Gift.Description + "　+" + Curriculum.EffectAmount(D.Gift.Effect, D.Gift.Values[D.Rank - 1]), 49, 430, 16);
            if (D.Rank < 3)
                ui.Text(string.Join("　", Conditions(D.Gift.Conditions, D.Rank - 1)), 49, 456, 15);
        }
        else ui.Text("入学までに、あなたの力に気づく出来事が訪れます。", 49, 436, 16, Muted);
        Rule(49, 488, 574);
        if (NextArt() is Art next)
        {
            int rank = D.Arts.GetValueOrDefault(next.Id);
            ui.Text($"次の技能　{next.Name} {Numerals[rank + 1]}", 49, 501, 19, Teal);
            ui.Text(string.Join("　", Conditions(next.Conditions, rank)), 49, 532, 15);
        }
        if (CS.RecentArts.Count > 0) ui.Text("最近の習得　" + CS.RecentArts[^1], 49, 566, 16, Muted);
        string campus = C.Academies[P.School].Name;
        ui.Text(CS.Phase == LifePhase.出生 ? "入学予定　" + campus : campus + "　" + C.Organizations[P.Organization], 675, 277, 21, Blue);
        if (CS.Phase == LifePhase.出生)
        {
            ui.Text(bg.Description, 675, 316, 16);
            ui.Text(bg.BirthDescription ?? $"容姿　{C.Appearances[P.Appearance]}　　気質　{string.Join("・", P.Profile.Traits)}", 675, 344, 16);
            ui.Text($"価値観　{P.Profile.Alignment}", 675, 372, 16, Teal);
        }
        else
        {
            ui.Text("バディ　" + (course.NameOf(CS.Buddy) ?? "未成立"), 675, 315, 18, Teal);
            var r = course.World.Relations.Values.Where(r => r.From == P.Id).MaxBy(r => r.Trust);
            if (r != null) ui.Text($"{course.NameOf(r.To)}　信頼 {r.Trust:0}　交流 {r.Meetings}回", 675, 345, 16);
            ui.Text("情勢　" + Situation(), 675, 373, 16);
        }
        Rule(675, 405, 550);
        ui.Text("最近の出来事", 675, 420, 19, Teal);
        var news = CS.News.AsEnumerable().Reverse().Select(n => $"{PeriodLabel(n.Week)}　{n.Text}");
        ui.Lines(news, 675, 451, 550, 6, ref chronicleScroll, 15);
    }
    void SkillsPage()
    {
        Panel(30, 259, 492, 344);
        if (ui.Button(GiftLine(), 42, 270, 468, 39, selectedArt < 0)) selectedArt = -1;
        for (int i = 0; i < Curriculum.Arts.Length; i++)
        {
            var art = Curriculum.Arts[i];
            string label = art.Name + "　" + Numerals[D.Arts.GetValueOrDefault(art.Id)];
            if (ui.Button(label, 42 + i % 2 * 237, 317 + i / 2 * 35, 231, 32, selectedArt == i)) selectedArt = i;
        }
        Panel(537, 259, 713, 344);
        if (selectedArt < 0)
        {
            ui.Text(GiftLine(), 557, 280, 22, Teal);
            if (!D.Revealed)
            {
                ui.Text("発覚後に効果と成長条件を確認できます。", 557, 328, 18);
                return;
            }
            var gift = D.Gift;
            ui.Text(gift.Description, 557, 315, 18);
            ui.Text("補正　" + string.Join("　", gift.Values.Select((v, i) => $"{Numerals[i + 1]} +{Curriculum.EffectAmount(gift.Effect, v)}")), 557, 345, 17, Muted);
            for (int n = 0; n < 2; n++)
            {
                int y = 389 + n * 103;
                ui.Text($"ランク {Numerals[n + 2]}　" + (D.Rank >= n + 2 ? "到達済み" : ""), 557, y, 18, Teal);
                ui.Text(string.Join("　", Conditions(gift.Conditions, n)), 557, y + 28, 16);
                ui.Text("達成数ごとの確率　" + string.Join("　", gift.Chance[n].Select((x, i) => $"{i}件 {x:0.#%}")), 557, y + 55, 16, Muted);
            }
            return;
        }
        var chosen = Curriculum.Arts[selectedArt];
        int rank = D.Arts.GetValueOrDefault(chosen.Id);
        ui.Text(chosen.Name + "　" + (rank == 0 ? "未習得" : Numerals[rank]), 557, 280, 22, Teal);
        ui.Text(Curriculum.EffectName(chosen.Effect) + "　各段階の条件をすべて満たすと習得", 557, 318, 17, Muted);
        for (int i = 0; i < 5; i++)
        {
            int y = 364 + i * 44;
            if (i == rank) Box(550, y - 10, 684, 38, Mint);
            ui.Text($"{Numerals[i + 1]}　+{Curriculum.EffectAmount(chosen.Effect, chosen.Values[i])}", 557, y, 16, Teal);
            ui.Text(string.Join("　", Conditions(chosen.Conditions, i)), 666, y, 15);
        }
    }
    string Situation() => course.World.Story.Stage switch { 0 => "平常", 1 => "組織間の対立", 2 => $"事件進行中　緊張 {CS.Tension:0}／合意 {CS.Accord:0}", _ => course.World.Story.Ending };
    IEnumerable<string> DetailLines()
    {
        if (courseTab == 1)
        {
            yield return $"体調　健康 {P.Health:0}　疲労 {P.Fatigue:0}　残り療養 {P.Recovery}期";
            yield return $"{course.Background.Origin}　{course.Background.Birth}　{C.Appearances[P.Appearance]}　{P.Profile.Alignment}";
            yield return $"性格　好奇心 {P.Curiosity}　社交性 {P.Sociability}　規律 {P.Discipline}　野心 {P.Ambition}";
            foreach (var f in CR.Focuses)
                yield return f.Name + "　" + string.Join("　", f.Stats.Select(i => $"{C.Skills[i]} {P.Skills[i]:0.#} (+{CS.Delta[i]:0.#}) 適性{StudentAssessment.TalentRank(P.Talent[i])}"));
        }
        if (courseTab == 3)
        {
            string rank = P.Organization == 0 ? "" : "　" + C.Ranks[P.Rank];
            yield return "バディ　" + (course.NameOf(CS.Buddy) ?? "未成立") + "　所属　" + C.Organizations[P.Organization] + rank;
            yield return "何度も行動を共にすると、互いの信頼や相性によって事件の頃にバディが成立します。";
            foreach (var r in course.World.Relations.Values.Where(r => r.From == P.Id).OrderByDescending(r => r.Trust))
            {
                int id = r.To;
                yield return $"{course.NameOf(id)}　{C.Organizations[course.World.Students[id].Organization]}　{course.Stance(id)}　信頼 {r.Trust:0}／相手 {course.World.FindRelation(id, P.Id)?.Trust:0}　恋愛 {r.Love:0}　敵意 {r.Hostility:0}　嫌悪 {r.Dislike:0}";
                var shared = CS.Moments.Where(m => (m.From == P.Id && m.To == id) || (m.From == id && m.To == P.Id))
                    .GroupBy(m => (m.Period, m.Kind)).TakeLast(3);
                yield return string.Join("　", shared.Select(g => $"{PeriodLabel(g.Key.Period)} {g.Key.Kind}" +
                    (g.Count() > 1 ? $"×{g.Count()}" : "")));
            }
        }
        if (courseTab == 4)
        {
            yield return Situation();
            if (course.IncidentPrompt.Length > 0) yield return course.IncidentPrompt;
            if (course.World.Story.Hero != null) yield return $"主人公　{course.NameOf(course.World.Story.Hero)}　友人役　{course.NameOf(course.World.Story.Friend)}　あなたは{course.Role}";
            foreach (var act in course.World.Story.History.AsEnumerable().Reverse()) yield return $"在学{act.Week}期　{act.Text}";
            foreach (var b in course.World.Battles.AsEnumerable().Reverse())
            {
                yield return $"第{b.Request.Week}期　{b.Request.Event}　{b.Outcome}";
                foreach (var p in b.Performances) yield return $"　{course.NameOf(p.Student)}　命中{p.Hits}　支援{p.Supports}　与ダメージ{p.Damage}　評価{p.Points:0}　療養{p.Recovery}期";
            }
        }
    }
    void CourseChoice()
    {
        if (CourseHeader(CS.Deciding ? "重大事件　／　介入の判断" : "幼少期の出来事", stories: true)) return;
        var prompt = CS.Stories.Take(CS.StoryIndex).LastOrDefault(s => s.Context.Choices.Length > 0 &&
            string.IsNullOrEmpty(s.Context.Answer));
        if (CS.ChildhoodChoice is string id)
        {
            var scene = Catalog.Childhood[id];
            ui.Text(DateLabel(), 50, 112, 18, Muted);
            ui.Text(scene.Title, 50, 148, 30, Teal);
            ui.Lines([prompt?.Summary ?? scene.Body], 50, 202, 1170, 3, ref overviewScroll, 21);
            ui.Text("どうする？", 50, 295, 19, Teal);
            ui.Text("条件と影響", 540, 295, 19, Teal);
            for (int i = 0; i < scene.Options.Length; i++)
            {
                int answer = i;
                var choice = prompt?.Context.Choices.ElementAtOrDefault(i);
                var option = scene.Options[i];
                int y = 335 + i * 67;
                if (ui.Button(choice?.Label ?? option.Label, 50, y, 1120, 51, enabled: choice?.Enabled ?? true))
                { ChangeCourse(() => course.Recall(answer)); return; }
                ChoiceDetail(choice == null ? $"条件なし　{option.Skill}・{option.Trait}" :
                    choice.Condition + "　" + choice.Hint, 540, y, 620, Teal);
            }
        }
        else
        {
            ui.Text($"第{CS.Rounds + 1}回　{C.Organizations[P.Organization]}　{course.Stance(P.Id)}　／　{course.Role}", 42, 94, 20, Teal);
            ui.Text($"緊張 {CS.Tension:0}　合意 {CS.Accord:0}　証拠 {CS.Evidence:0}　議会支持 {CS.Control:0}", 738, 96, 18, Blue);
            string overview = prompt?.Summary ?? course.IncidentPrompt;
            if (!overview.Contains(course.IncidentPrompt)) overview += "　" + course.IncidentPrompt;
            ui.Lines([overview], 42, 125, 1196, 2, ref overviewScroll, 16);
            string hero = Fit(course.NameOf(course.World.Story.Hero) ?? "未定", 13);
            ui.Text($"主人公 {hero}　　バディ {course.NameOf(CS.Buddy) ?? "未成立"}　　数値は能力・技能・経験・所属・協力の合計と必要値", 42, 179, 15, Muted);
            int i = 0;
            foreach (var r in Coup.Definition.Routes)
            {
                int y = 205 + i++ * 61;
                var option = prompt?.Context.Choices.FirstOrDefault(c => c.Id == r.Id);
                bool available = option?.Enabled ?? course.Available(r);
                string label = option?.Label ?? course.RouteName(r);
                if (ui.Button(available ? label : "条件未達　" + label, 42, y, 333, 48, enabled: available))
                { ChangeCourse(() => course.Intervene(r.Id)); return; }
                string need = option?.Condition ?? (r.Stat < 0 ? "条件なし" : $"{C.Skills[r.Stat]}等 {course.RouteScore(r):0.#}/{r.Threshold}");
                if (r.Id == "accord") need += $"　現在の信頼 {course.Read(P, "trust"):0}";
                if (r.Id == "field" && P.Recovery > 0) need += "　療養中";
                ChoiceDetail(need, 395, y, 410, available ? Blue : Muted);
                ChoiceDetail(option?.Hint ?? course.RouteHint(r), 818, y, 420, available ? Teal : Muted);
            }
            ui.Text($"合意＋証拠 {Coup.Definition.Reform}で改革　／　議会支持 {Coup.Definition.Control}で体制維持　／　緊張 {Coup.Definition.Takeover}で新体制へ", 42, 577, 16, Muted);
        }
        Transport("choice", "回答", () => { }, blocked: "選択待ち");
    }
    void CourseArena()
    {
        var a = course.CurrentArena();
        if (CourseHeader(a.Request.Event)) return;
        if (observedArena != a)
        {
            observedArena = a;
            accumulator = 0;
            arenaPaused = false;
            changeScroll = 0;
            speed = clock.Mode == Pace.Fast ? 6 : 1;
        }
        ui.Text($"{a.Seconds:0.0} / 60 秒　　{a.Request.Reason}", 32, 103, 20, Blue);
        DrawBoard(a, course.World);
        Panel(676, 143, 575, 462);
        IEnumerable<string> Report()
        {
            foreach (var signal in a.Signals.TakeLast(3).Reverse())
                yield return $"{course.NameOf(signal.From)} → {course.NameOf(signal.To)}　{signal.Action} {signal.Amount}";
            foreach (var p in a.Players)
            {
                int hits = a.Signals.Count(s => s.From == p.Id && s.Action == ArenaAction.攻撃 && s.Amount > 0);
                int aid = a.Signals.Count(s => s.From == p.Id && s.Action == ArenaAction.支援 && s.Amount > 0);
                yield return $"{TeamName(p.Team)}　{Fit(p.Person.Name, 10)}　HP {p.Hp}/{p.MaxHp}　{p.Action}　命中{hits}　支援{aid}";
            }
            foreach (var bonus in CS.ArenaBonuses.OrderByDescending(b => b.Student == P.Id))
                yield return $"{course.NameOf(bonus.Student)}　{bonus.Source}　{bonus.Stat} +{bonus.Amount:0.#}";
        }
        ui.Text("各人の行動と適用中の補正", 692, 159, 20, Teal);
        ui.Lines(Report(), 692, 192, 542, 16, ref changeScroll, 16);
        if (ui.Button(arenaPaused ? "再開" : "一時停止", 32, 635, 130, 48)) arenaPaused = !arenaPaused;
        int speedX = 191;
        foreach (int rate in new[] { 1, 3, 6 })
        {
            if (ui.Button(rate + "倍速", speedX, 635, 106, 48, speed == rate)) speed = rate;
            speedX += 115;
        }
        ui.Text("青組があなたのチーム", 571, 651, 17, Teal);
        if (ui.Button("結果まで進む", 968, 635, 276, 48, true) || clock.Mode == Pace.Skip && !arenaPaused)
        { ChangeCourse(course.FinishBattle); return; }
        if (arenaPaused) return;
        accumulator += Math.Min(.25, Raylib.GetFrameTime()) * speed;
        while (accumulator >= 1.0 / Arena.TicksPerSecond && course.World.StagedBattle != null)
        { course.StepArena(); accumulator -= 1.0 / Arena.TicksPerSecond; }
        if (course.World.StagedBattle == null) store.Save(course);
    }
    void RecordPage(Graduation r)
    {
        ui.Text("学園のその後　" + r.WorldEnding, 48, 106, 29, Teal);
        ui.Text("卒業後の進路　" + r.PersonalEnding, 48, 153, 27);
        if (ui.Button("イベント履歴を読む", 980, 123, 256, 48, true, r.Stories.Count > 0))
            OpenHistory(r.Stories);
        Panel(32, 211, 1216, 390);
        IEnumerable<string> Lines()
        {
            yield return $"{r.Name}　{r.School}　{r.Organization}　配役 {r.Role}　生い立ち {r.Background.Origin} {r.Background.Birth}";
            yield return $"超常性　{r.Gift} {Numerals[r.GiftRank]}　バディ　{r.Buddy ?? "未成立"} {r.BuddyRelation}";
            foreach (var relationship in r.Relationships) yield return relationship;
            yield return $"事件　{r.Scenario}　主人公 {r.Protagonist}　友人役 {r.Friend}";
            foreach (var act in r.Interventions)
            {
                var report = r.Stories.FirstOrDefault(e => e.Context.Id == "coup.result" &&
                    e.Context.Period == CR.BirthPeriods + act.Period);
                yield return $"在学{act.Period}期　{report?.Summary ?? act.Result}";
            }
            yield return "重点の履歴　" + string.Join(" → ", r.FocusHistory.Select(f => $"{PeriodLabel(f.Period)} {CR.Focuses[f.Focus].Name}"));
            yield return "獲得実績　" + string.Join("　", r.Achievements);
            yield return "習得技能　" + string.Join("　", r.Skills.Select(x => x.Key + " " + Numerals[x.Value]));
            yield return "能力　入学 → 卒業";
            foreach (var f in CR.Focuses) yield return string.Join("　", f.Stats.Select(i => $"{C.Skills[i]} {r.Entry[i]:0.#} → {r.Final[i]:0.#}"));
            foreach (var b in r.Battles) yield return $"第{b.Period}期　{b.Event}　{(b.Winner < 0 ? "引分" : b.Winner == 0 ? "勝利" : "敗北")}　評価 {b.Player.Points:0} ／ 命中 {b.Player.Hits} ／ 支援 {b.Player.Supports}";
        }
        ui.Lines(Lines(), 52, 229, 1168, 13, ref scroll, 18);
    }
    void CampaignAlbums()
    {
        if (StoryOverlay()) return;
        Header("卒業記録");
        if (showAchievements)
        {
            ui.Text($"これまでに獲得した実績　{earned.Length}件", 48, 126, 26, Teal);
            Panel(32, 181, 1216, 420);
            for (int i = 0; i < earned.Length; i++)
            {
                int x = 60 + i % 3 * 390, y = 213 + i / 3 * 52;
                Box(x, y + 4, 9, 12, Gold);
                ui.Text(earned[i], x + 22, y, 20, Blue);
            }
        }
        else if (graduations.Length > 0) RecordPage(graduations[albumPage]);
        else ui.Text("卒業した生徒の記録がここに残ります。", 54, 180, 24);
        if (ui.Button("前の記録", 32, 624, 156, 48, enabled: !showAchievements && albumPage > 0)) { albumPage--; scroll = 0; }
        if (ui.Button("次の記録", 202, 624, 156, 48, enabled: !showAchievements && albumPage + 1 < graduations.Length)) { albumPage++; scroll = 0; }
        ui.Text($"卒業記録 {graduations.Length}件", 400, 638, 18);
        if (ui.Button(showAchievements ? "卒業記録へ" : $"通算実績　{earned.Length}件", 646, 624, 278, 48))
            showAchievements = !showAchievements;
        if (ui.Button("表紙へ", 1010, 624, 230, 48, true)) screen = "表紙";
    }
}
