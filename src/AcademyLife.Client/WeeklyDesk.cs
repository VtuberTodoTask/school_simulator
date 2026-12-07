using AcademyLife.Core;
using static AcademyLife.Client.Paper;

namespace AcademyLife.Client;

internal sealed partial class JournalApp
{
    int journalWeek = -1, eventPage, skillScroll, relationScroll, newsScroll;
    int LatestWeek => W.CurrentReport?.Week ?? Math.Max(1, W.Weeks);
    static string Fit(string text, int chars) => text.Length <= chars ? text : text[..(chars - 1)] + "…";

    void WeekDesk()
    {
        var p = W.Player;
        var report = W.Reports.LastOrDefault();
        Panel(24, 153, 326, 236);
        ui.Text("週間方針", 39, 169, 22);
        ui.Text($"配分 {draft.Sum()} / 10", 204, 174, 16, Teal);
        for (int i = 0; i < 5; i++)
        {
            int y = 205 + i * 35;
            ui.Text(C.Activities[i], 40, y + 6, 17);
            for (int j = 0; j < 10; j++) Box(119 + 7 * j, y + 12, 5, 8, j < draft[i] ? Teal : Line);
            if (ui.Button("−", 202, y, 35, 28, enabled: draft[i] > 0)) EditPoint(i, -1);
            ui.Text(draft[i].ToString(), 252, y + 6, 17);
            if (ui.Button("＋", 281, y, 35, 28, enabled: draft[i] < 10)) EditPoint(i, 1);
        }
        bool valid = draft.Sum() == 10;
        if (valid && !draft.SequenceEqual(p.Policy.Values())) sim!.SetPolicy(new(draft[0], draft[1], draft[2], draft[3], draft[4]));

        Panel(24, 399, 326, 204);
        ui.Text(Fit(p.Name, 11), 40, 414, 23);
        ui.Text(C.Academies[p.School].Name, 40, 447, 17, Muted);
        ui.Text($"{C.Organizations[p.Organization]}　{Rank(p)}", 40, 472, 16);
        string Stat(string field, double value)
        {
            var delta = report?.Totals.FirstOrDefault(c => c.Field == field)?.Delta;
            return $"{field} {value:0}" + (delta is double d ? $" ({StatChange.Signed(d)})" : "");
        }
        ui.Text(Stat("健康", p.Health), 40, 505, 15);
        ui.Text(Stat("疲労", p.Fatigue), 186, 505, 15);
        ui.Text(Stat("幸福", p.Happiness), 40, 532, 15);
        ui.Text(Stat("気力", p.Energy), 186, 532, 15);
        ui.Text(Stat("認知度", p.Fame), 40, 564, 15, Teal);
        if (p.Recovery > 0) ui.Text($"負傷　残り{p.Recovery}週", 187, 564, 15);

        DrawWeekLog();
        DrawNews();
        Panel(870, 153, 386, 203);
        ui.Text("今週の能力変動", 886, 168, 22);
        ui.Text("現在値　／　週差", 1111, 174, 14, Muted);
        IEnumerable<string> Skills()
        {
            foreach (var change in report?.Totals.Where(c => c.Field is "所属" or "役職" or "交際" or "負傷") ?? [])
                yield return change.Describe();
            foreach (var i in Enumerable.Range(0, p.Skills.Length)
                         .OrderByDescending(i => report?.Totals.Any(c => c.Field == C.Skills[i]) == true))
            {
                var change = report?.Totals.FirstOrDefault(c => c.Field == C.Skills[i]);
                yield return $"{C.Skills[i]}　{p.Skills[i]:0.##}　{(change?.Delta is double d ? StatChange.Signed(d) + "　" + change.Cause : "—")}";
            }
        }
        ui.Lines(Skills(), 886, 205, 351, 6, ref skillScroll, 15);
        Panel(870, 366, 386, 237);
        ui.Text("交友と今週の変化", 886, 384, 22);
        IEnumerable<string> Friends()
        {
            var people = W.Relations.Values.Where(r => r.From == p.Id)
                .OrderByDescending(r => p.Partner == r.To)
                .ThenByDescending(r => report?.Totals.Any(c => c.Peer == r.To) == true)
                .ThenByDescending(r => r.Trust + r.Love).Take(8);
            foreach (var r in people)
            {
                yield return W.Students[r.To].Name + (p.Partner == r.To ? "　交際中" : "");
                string Feeling(string field, double value)
                {
                    double? delta = report?.Totals.FirstOrDefault(c => c.Field == field && c.Peer == r.To)?.Delta;
                    return $"{field} {value:0}" + (delta is double d ? $" ({StatChange.Signed(d)})" : "");
                }
                yield return Feeling("信頼", r.Trust) + "　" + Feeling("恋愛", r.Love);
                yield return Feeling("敵意", r.Hostility) + "　" + Feeling("嫌悪", r.Dislike);
            }
        }
        ui.Lines(Friends(), 886, 420, 350, 7, ref relationScroll, 15);
    }

    void WeekTransport()
    {
        string? reason = draft.Sum() != 10 ? "方針を合計10に配分" : journalWeek >= 0 ? "過去の週を閲覧中" : null;
        Transport($"week-{W.Weeks}-{tab}", "次の週", () => { Step(clock.Mode == Pace.Skip ? 12 : 1); eventPage = 0; }, blocked: reason);
    }

    void EditPoint(int i, int delta)
    {
        draft[i] += delta;
        clock.Reset();
    }

    void DrawWeekLog()
    {
        Panel(360, 153, 500, 289);
        int latest = W.Weeks;
        int week = journalWeek < 0 ? latest : Math.Clamp(journalWeek, 0, latest);
        ui.Text("週間ログ", 375, 170, 22);
        ui.Text(WeekReport.Date(week), 492, 175, 15, Muted);
        if (ui.Button("前週", 680, 162, 54, 32, enabled: week > 0)) { journalWeek = week - 1; eventPage = 0; }
        if (ui.Button("次週", 739, 162, 54, 32, enabled: week < latest))
        { journalWeek = week + 1 == latest ? -1 : week + 1; eventPage = 0; }
        if (ui.Button("最新", 798, 162, 54, 32, enabled: journalWeek >= 0)) { journalWeek = -1; eventPage = 0; }
        var entries = W.Diary.Entries.Select((e, i) => (e, i)).Where(x => x.e.Week == week).ToArray();
        if (entries.Length == 0)
        {
            ui.Text("この週は大きな出来事なし", 378, 226, 19, Muted);
            if (week == latest) ui.Text("授業・自由活動の成果は右の週差に反映。", 378, 265, 16);
        }
        eventPage = Math.Clamp(eventPage, 0, Math.Max(0, (entries.Length - 1) / 3));
        for (int k = 0; k < 3 && eventPage * 3 + k < entries.Length; k++)
        {
            var (e, index) = entries[eventPage * 3 + k];
            int y = 209 + 68 * k;
            if (ui.Button($"Lv.{e.Importance}　{Fit(e.Title, 21)}", 375, y, 468, 30))
            { review = index; clock.Reset(); }
            string effect = e.Changes.FirstOrDefault() is { } c ? "　" + c.Field + (c.Delta is double d ? StatChange.Signed(d) : "変更") : "";
            if (e.Importance == 1)
            {
                Box(375, y + 31, 3, 33, Teal);
                ui.Text(Fit(e.Body, 32), 383, y + 32, 14);
            }
            ui.Text(Fit(e.Result, Math.Max(12, 30 - effect.Length)) + effect, 383,
                y + (e.Importance == 1 ? 49 : 35), 14, e.Importance == 0 ? Muted : Teal);
        }
        if (entries.Length <= 3) return;
        if (ui.Button("前の3件", 655, 407, 85, 29, enabled: eventPage > 0)) eventPage--;
        if (ui.Button("次の3件", 748, 407, 95, 29, enabled: (eventPage + 1) * 3 < entries.Length)) eventPage++;
    }

    void DrawNews()
    {
        Panel(360, 452, 500, 151);
        ui.Text("学内・対校ニュース", 375, 467, 21);
        var publicNodes = W.Definition.Nodes.Where(n => n.Kind == "news").Select(n => n.Scene).ToHashSet();
        var notes = W.Diary.Entries.Where(e => e.Category is "年間行事" or "学園社会" || publicNodes.Contains(e.Id))
            .Select(e => (e.Week, Text: $"{e.Title}　{e.Result}"));
        var matches = W.Battles.Where(b => b.Request.Match)
            .Select(b => (b.Request.Week, Text: $"対校試合　{C.Academies[b.Winner].Name}が勝利。"));
        var news = notes.Concat(matches).OrderByDescending(n => n.Week).Take(8)
            .Select(n => $"{WeekReport.Date(n.Week)}　{n.Text}").DefaultIfEmpty("掲示されたニュースはまだありません。");
        ui.Lines(news, 376, 506, 462, 4, ref newsScroll, 15);
    }
}
