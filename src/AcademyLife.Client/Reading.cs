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

    void PaceButtons(int x, int y, bool enabled = true)
    {
        foreach (var (mode, label) in new[] { (Pace.Auto, "自動"), (Pace.Fast, "高速"), (Pace.Skip, "スキップ") })
        {
            if (ui.Button(pace == mode ? "一時停止" : label, x, y, 120, 42, pace == mode, enabled))
            {
                pace = pace == mode ? Pace.Manual : mode;
                displayed = -1;
            }
            x += 128;
        }
    }

    void OmitReadings()
    {
        if (pace is Pace.Skip or Pace.Fast) W.Diary.OmitReadings(pace == Pace.Skip);
    }

    void ReadScene(Experience e)
    {
        var d = W.Diary;
        bool history = review >= 0;
        int index = history ? review : d.ReadCount;
        if (displayed != index)
        {
            displayed = index;
            subScroll = 0;
            nextTick = Raylib.GetTime() + Math.Max(5, (e.Body.Length + e.Dialogue.Length + e.Result.Length) / 8.0);
        }
        ui.Text(history ? "手帳を読み返す" : "生活の記録", 32, 110, 23, Teal);
        Panel(30, 162, 1220, 503);
        Box(30, 162, 7, 503, e.Importance >= 2 ? Gold : Teal);
        ui.Text($"{e.Category}　／　{e.Date}", 64, 186, 18, Teal);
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
        }
        ui.Lines(TextLines(), 66, 297, 1145, 9, ref subScroll, 20);
        if (history)
        {
            if (ui.Button("前の出来事", 64, 595, 170, enabled: review > 0)) review--;
            if (ui.Button("次の出来事", 246, 595, 170, enabled: review + 1 < d.Entries.Count)) review++;
            if (ui.Button("週間手帳へ", 998, 595, 208, primary: true)) review = -1;
            return;
        }
        if (waiting)
        {
            var options = W.Pending!.Options;
            for (int i = 0; i < options.Length; i++)
                if (ui.Button(options[i], 64 + i * 305, 595, 291, 46, primary: i == 0))
                {
                    sim!.Answer(i);
                    SaveGraduation();
                    displayed = -1;
                    return;
                }
            return;
        }
        PaceButtons(64, 595);
        if (ui.Button("読み終える", 998, 595, 208, 46, true) ||
            (pace == Pace.Auto && e.Importance < 2 && Raylib.GetTime() >= nextTick)) d.MarkRead();
    }
}
