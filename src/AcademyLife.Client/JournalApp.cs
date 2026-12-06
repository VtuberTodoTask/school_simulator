using AcademyLife.Core;
using Raylib_cs;
using static AcademyLife.Client.Paper;

namespace AcademyLife.Client;

internal sealed partial class JournalApp(int? fixedSeed) : IDisposable
{
    readonly Paper ui = new();
    readonly Storage storage = new(Environment.GetEnvironmentVariable("ACADEMYLIFE_DATA_DIR"));
    static Campus C => Catalog.Campus;
    Simulation? sim;
    WorldState W => sim!.World;
    string screen = "表紙", tab = "週間手帳", name = "", gender = "その他", status = "";
    int[] draft = WeeklyPolicy.Balanced.Values();
    int scroll, subScroll, facility, albumPage;
    enum Pace { Manual, Auto, Fast, Skip }
    Pace pace;
    bool reveal, exit;
    int review = -1, displayed = -1;
    double nextTick;
    LifeRecord? record;
    List<LifeRecord> albums = [];
    static readonly string[] Tabs = ["週間手帳", "能力", "施設", "交友", "競技記録", "デバッグ"];
    public void Dispose() => ui.Dispose();

    public void Run()
    {
        while (!exit && !Raylib.WindowShouldClose())
        {
            ui.Begin();
            try
            {
                switch (screen)
                {
                    case "表紙": Cover(); break;
                    case "入学": Enrollment(); break;
                    case "アルバム": Album(); break;
                    case "卒業": Epilogue(); break;
                    default: Desk(); break;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
            { pace = Pace.Manual; status = ex.Message; }
            if (status.Length > 0) ui.Text(string.Concat(status.Take(82)), 30, 689, 15, Muted);
            Paper.End();
        }
    }

    void Header(string title)
    {
        Box(0, 0, 1280, 84, Blue);
        Box(30, 20, 5, 44, Gold);
        ui.Text(title, 50, 26, 30, White);
        ui.Text("ACADEMY LIFE   /   学園生活手帳", 900, 35, 18, Mint);
    }

    void Cover()
    {
        Box(0, 0, 552, 720, Blue);
        for (int i = 0; i < 16; i++) Box(48, 480 + i * 13, 420, 1, Muted);
        Box(54, 80, 62, 6, Gold);
        ui.Text("ACADEMY LIFE", 52, 118, 43, Mint);
        ui.Text("学園生活手帳", 46, 204, 68, White);
        ui.Text("あなたは主人公になれるか、", 54, 330, 24, White);
        ui.Text("それともモブになるか？", 54, 370, 24, White);
        ui.Text("入学から卒業までの記録", 54, 642, 19, Mint);
        ui.Text("手帳を開く", 670, 128, 38);
        Rule(670, 191, 460);
        if (ui.Button("新しく入学する", 670, 222, 460, 56, true)) { screen = "入学"; status = ""; }
        if (ui.Button("途中から再開", 670, 294, 460, 56, enabled: storage.HasSave)) Enter(storage.Load());
        if (ui.Button("卒業アルバム", 670, 366, 460, 56))
        { albums = storage.Album().ToList(); albumPage = 0; screen = "アルバム"; status = ""; }
        if (ui.Button("終了", 670, 467, 200)) exit = true;
    }

    void Enrollment()
    {
        Header("入学届");
        Panel(196, 130, 888, 452);
        ui.Text("新入生登録", 236, 164, 32);
        Rule(236, 216, 800);
        ui.Text("氏名", 236, 255, 20);
        if (ui.Button(name.Length == 0 ? "クリックして名前を入力" : name, 395, 242, 610, 50)) EditName();
        ui.Text("性別", 236, 335, 20);
        for (int i = 0; i < C.Genders.Length; i++)
            if (ui.Button(C.Genders[i], 395 + i * 166, 322, 156, 48, gender == C.Genders[i])) gender = C.Genders[i];
        ui.Text("学園、外見、能力、初期の交友関係は入学時に決まります。", 236, 417, 19, Muted);
        if (ui.Button("表紙へ", 236, 490, 144)) screen = "表紙";
        if (ui.Button("入学する", 784, 480, 220, 54, true, !string.IsNullOrWhiteSpace(name)))
            Enter(Simulation.Enroll(fixedSeed ?? Random.Shared.Next(), name, gender));
    }

    void EditName()
    {
        using var form = new Form { Text = "入学届　氏名", ClientSize = new(380, 108),
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            StartPosition = FormStartPosition.CenterScreen, TopMost = true };
        var input = new TextBox { Text = name, MaxLength = 24, Left = 16, Width = 348, Top = 16, ImeMode = ImeMode.On };
        var ok = new System.Windows.Forms.Button { Text = "確定", Left = 264, Top = 61, Width = 100, DialogResult = DialogResult.OK };
        form.Controls.AddRange([input, ok]);
        form.AcceptButton = ok;
        form.Shown += (_, _) => { input.Focus(); input.SelectAll(); };
        if (form.ShowDialog() == DialogResult.OK) name = input.Text.Trim();
    }

    void Enter(Simulation game)
    {
        sim = game;
        draft = W.Player.Policy.Values();
        scroll = subScroll = 0;
        pace = Pace.Manual;
        review = displayed = -1;
        reveal = false;
        status = "";
        tab = "週間手帳";
        screen = "在学";
        if (W.Record != null && W.Diary.Unread == null) Graduate();
    }

    void Graduate()
    {
        record = W.Record!;
        pace = Pace.Manual;
        reveal = false;
        scroll = 0;
        storage.Archive(record);
        storage.Save(W);
        screen = "卒業";
    }

    void Step(int count)
    {
        status = "";
        for (int i = 0; i < count && W.Pending == null && W.Record == null; i++)
        {
            sim!.AdvanceWeek();
            OmitReadings();
            if (W.Diary.Unread != null) break;
        }
        SaveGraduation();
    }

    void Desk()
    {
        OmitReadings();
        if (W.Record != null && W.Diary.Unread == null && review < 0) { Graduate(); return; }
        var diary = W.Diary;
        var entry = review >= 0 ? diary.Entries[review] : diary.Unread;
        Header(entry?.Date ?? $"第{W.Year}年度　 第{W.Week:00}週");
        if (ui.Button("保存", 1002, 99, 86))
        { storage.Save(W); status = "この時点の手帳を保存しました。"; }
        if (ui.Button("保存して表紙へ", 1098, 99, 150))
        { storage.Save(W); pace = Pace.Manual; status = ""; screen = "表紙"; return; }
        if (entry != null) { ReadScene(entry); return; }
        displayed = -1;
        if (W.Pending is { } choice) { ChoiceScreen(choice); return; }
        for (int i = 0; i < Tabs.Length; i++)
            if (ui.Button(Tabs[i], 30 + i * 130, 99, 122, primary: tab == Tabs[i]))
            { tab = Tabs[i]; scroll = subScroll = 0; pace = Pace.Manual; }
        switch (tab)
        {
            case "週間手帳": WeekDesk(); break;
            case "施設": Facilities(); break;
            case "能力": Abilities(); break;
            case "交友": Relationships(); break;
            case "競技記録": Battles(); break;
            default: DebugView(); break;
        }
        if (pace != Pace.Manual && Raylib.GetTime() >= nextTick)
        { Step(pace == Pace.Skip ? 12 : 1); nextTick = Raylib.GetTime() + 0.15; }
    }

    void ChoiceScreen(Choice choice)
    {
        Panel(100, 168, 1080, 455);
        Box(100, 168, 8, 455, Gold);
        ui.Text("重要な選択", 146, 207, 32);
        int y = 284;
        foreach (string line in Wrap(choice.Text, 950, 25)) { ui.Text(line, 146, y, 25); y += 38; }
        for (int i = 0; i < choice.Options.Length; i++)
            if (ui.Button(choice.Options[i], 145 + 190 * i, 478, 180, 57, i == 0))
            {
                sim!.Answer(i);
                SaveGraduation();
                return;
            }
    }

    void WeekDesk()
    {
        var p = W.Player;
        Panel(30, 162, 568, 490);
        ui.Text("週間方針", 54, 188, 30);
        ui.Text($"配分　{draft.Sum()} / 10", 384, 199, 19, Teal);
        Rule(54, 236, 518);
        for (int i = 0; i < 5; i++)
        {
            int y = 255 + 54 * i;
            ui.Text(C.Activities[i], 55, y + 8, 22);
            for (int j = 0; j < 10; j++) Box(201 + j * 15, y + 12, 11, 16, j < draft[i] ? Teal : Line);
            if (ui.Button("−", 374, y, 44, 38, enabled: draft[i] > 0)) { draft[i]--; pace = Pace.Manual; }
            ui.Text(draft[i].ToString(), 436, y + 9, 21);
            if (ui.Button("＋", 482, y, 44, 38, enabled: draft[i] < 10)) { draft[i]++; pace = Pace.Manual; }
        }
        Rule(54, 535, 518);
        bool valid = draft.Sum() == 10;
        if (valid && !draft.SequenceEqual(p.Policy.Values())) sim!.SetPolicy(new(draft[0], draft[1], draft[2], draft[3], draft[4]));
        ui.Text(valid ? "次の週にもこの配分を引き継ぎます。" : "進行するには合計を10にしてください。", 55, 549, 17, Muted);
        if (ui.Button("1週進む", 54, 590, 117, 42, true, valid)) { pace = Pace.Manual; Step(1); }
        PaceButtons(180, 590, valid);
        Panel(620, 162, 630, 166);
        ui.Text(p.Name, 644, 183, p.Name.Length > 21 ? 24 : 27);
        ui.Text($"{C.Academies[p.School].Name}　{C.Organizations[p.Organization]}　{Rank(p)}", 644, 230, 18);
        ui.Text($"健康 {p.Health:0}　疲労 {p.Fatigue:0}　幸福 {p.Happiness:0}　気力 {p.Energy:0}", 644, 273, 18, Teal);
        Panel(620, 346, 630, 306);
        ui.Text("今週までの記録", 644, 369, 25);
        if (ui.Button("手帳を読み返す", 1043, 356, 179, enabled: W.Diary.Entries.Count > 0))
        { review = W.Diary.Entries.Count - 1; pace = Pace.Manual; }
        Rule(644, 412, 578);
        ui.Lines(W.Diary.Entries.AsEnumerable().Reverse().Select(e => $"{e.Date}　{e.Title}"), 644, 430, 576, 8, ref scroll);
    }
    static string Rank(Student s) => s.Organization == 0 ? "—" : C.Ranks[s.Rank];
    static string LogLine(LogEntry e) => e.Week == 0 ? $"入学　{e.Text}" : $"{(e.Week - 1) / 52 + 1}年{(e.Week - 1) % 52 + 1:00}週　{e.Text}";
}
