using AcademyLife.Core;
using static AcademyLife.Client.Paper;

namespace AcademyLife.Client;

internal sealed partial class JournalApp
{
    void AdmissionDesk()
    {
        bool choosing = W.Admission == AdmissionPhase.Prologue;
        Header(choosing ? "入学前の記憶" : "人物紹介");
        if (SaveButtons()) return;
        var p = W.Player;
        var bio = p.Profile.Public();
        ui.Text(Fit(p.Name, 24) + "　／　" + C.Academies[p.School].Name, 36, 106, 23, Teal);
        if (choosing)
        {
            var scene = sim!.CurrentChildhood;
            Panel(60, 165, 1160, 485);
            ui.Text($"{bio.Origin}　／　入学前の出来事 {bio.Memories.Length + 1} / 3", 92, 194, 20, Muted);
            ui.Text(bio.Description, 92, 242, 19);
            ui.Text(scene.Title, 92, 299, 32);
            int y = 353;
            foreach (var line in Wrap(scene.Body, 1040, 22)) { ui.Text(line, 92, y, 22); y += 29; }
            for (int i = 0; i < scene.Options.Length; i++)
                if (ui.Button(scene.Options[i].Label, 92, 443 + i * 59, 1088, 47))
                { sim.AnswerChildhood(i); subScroll = 0; return; }
            return;
        }
        Panel(30, 163, 548, 445);
        ui.Text(bio.Origin, 50, 182, 27);
        IEnumerable<string> Life()
        {
            yield return $"{p.Gender}　／　{C.Origins[p.Origin]}";
            yield return bio.Description;
            if (bio.Birth != null) yield return $"{bio.Birth}　{bio.BirthDescription}";
            yield return $"好奇心 {p.Curiosity}　社交性 {p.Sociability}　規律 {p.Discipline}　野心 {p.Ambition}";
            yield return $"アライメント　{bio.Alignment}";
            yield return "特性　" + string.Join("・", bio.Traits);
            foreach (var memory in bio.Memories) yield return $"{memory.Title}　─　{memory.Action}";
        }
        ui.Lines(Life(), 50, 233, 503, 13, ref subScroll, 17);
        for (int side = 0; side < 2; side++)
        {
            int x = 590 + side * 330;
            Panel(x, 163, 320, 445);
            ui.Text(side == 0 ? "基礎能力" : "戦闘能力", x + 15, 182, 24);
            ui.Text("能力　　　　現在　適性　潜在", x + 15, 232, 17, Muted);
            Rule(x + 15, 261, 287);
            for (int k = 0; k < 8; k++)
            {
                int i = side * 8 + k, y = 277 + k * 38;
                ui.Text(C.Skills[i], x + 15, y, 18);
                ui.Text(p.Skills[i].ToString("0.#"), x + 128, y, 18);
                ui.Text(StudentAssessment.TalentRank(p.Talent[i]), x + 193, y, 19, Teal);
                ui.Text(StudentAssessment.CapRank(p.Cap[i]), x + 247, y, 19, Blue);
            }
        }
        ui.Text(StudentAssessment.Strengths(p), 33, 629, 18, Blue);
        if (ui.Button(browseProfile ? "手帳へ戻る" : "学園生活を始める", 1000, 622, 244, 52, true))
        {
            if (!browseProfile) sim!.OpenSchool();
            browseProfile = false; clock.Reset(); subScroll = 0;
        }
    }
}
