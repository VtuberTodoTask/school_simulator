using AcademyLife.Core;
using Raylib_cs;
using static AcademyLife.Client.Paper;

namespace AcademyLife.Client;

internal sealed partial class JournalApp
{
    void SaveGraduation()
    {
        if (W.Record == null) return;
        storage.Archive(W.Record);
        storage.Save(W);
    }

    void OmitReadings() => W.Diary.OmitReadings(clock.Mode == Pace.Skip);

    void ReadScene(Experience e)
    {
        var d = W.Diary;
        bool history = review >= 0;
        if (!history) d.OpenForwardEntry();
        int index = history ? review : d.ReadCount;
        if (displayed != index)
        {
            displayed = index;
            subScroll = 0;
            clock.Reset();
        }
        ui.Text(history ? "手帳を読み返す" : "生活の記録", 32, 110, 23, Teal);
        Panel(30, 162, 1220, 440);
        Box(30, 162, 7, 440, e.Importance == 3 ? Gold : Teal);
        ui.Text($"Lv.{e.Importance}　{e.Category}　／　{(e.Importance == 3 ? "重大な出来事" : e.Date)}", 64, 186, 18, Teal);
        ui.Text(e.Title, 64, 226, 33);
        Rule(64, 277, 1152);
        bool waiting = !history && d.Awaiting == index && W.Pending != null;
        IEnumerable<string> TextLines()
        {
            yield return "登場　" + e.Cast;
            if (e.Past.Length > 0) yield return e.Past;
            yield return "";
            yield return e.Body;
            if (e.Dialogue.Length > 0) yield return e.Dialogue;
            if (e.Answer.Length > 0) yield return $"選択　{e.Answer}";
            if (e.Result.Length > 0) yield return $"その後　{e.Result}";
            foreach (var c in e.Changes) yield return $"{c.Describe()}　／　{c.Cause}";
            if (!waiting && e.Changes.Count == 0) yield return "この出来事で記録された数値変動はありません。";
        }
        ui.Lines(TextLines(), 66, 297, 1145, waiting || history ? 7 : 10, ref subScroll, 20);
        if (history)
        {
            if (ui.Button("前の出来事", 64, 549, 170, enabled: review > 0)) review--;
            if (ui.Button("次の出来事", 246, 549, 170, enabled: review + 1 < d.Entries.Count)) review++;
            if (ui.Button("週間手帳へ", 998, 549, 208, primary: true)) { review = -1; clock.Reset(); }
            Transport("history-" + index, "履歴", () => { }, blocked: "履歴を閲覧中");
            return;
        }
        if (waiting)
        {
            var options = W.Pending!.Options;
            for (int i = 0; i < options.Length; i++)
                if (ui.Button(options[i], 64 + i * 305, 549, 291, 46, primary: i == 0))
                {
                    sim!.Answer(i);
                    SaveGraduation();
                    displayed = -1;
                    return;
                }
            Transport("answer-" + index, "回答", () => { }, blocked: "選択肢の回答待ち");
            return;
        }
        Transport("scene-" + index, "読了", d.MarkRead, e);
    }
}
