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
    bool browseProfile;
    int scroll, subScroll, facility, albumPage;
    bool reveal, exit;
    int review = -1, displayed = -1;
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
                    case "育成": CampaignDesk(); break;
                    case "卒業記録": CampaignAlbums(); break;
                    case "表紙": Cover(); break;
                    case "入学": Enrollment(); break;
                    case "競技テスト": LabScreen(); break;
                    case "アルバム": Album(); break;
                    case "卒業": Epilogue(); break;
                    default: Desk(); break;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
            { clock.Set(Pace.Manual); status = ex.Message; }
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
        ui.Text("生まれ持った力を、どう育てるか。", 54, 330, 24, White);
        ui.Text("自治学園で過ごす、あなたの三年間。", 54, 370, 24, White);
        ui.Text("出生から卒業までの記録　／　v0.7", 54, 642, 19, Mint);
        ui.Text("手帳を開く", 670, 128, 38);
        Rule(670, 191, 460);
        if (ui.Button("新しい人生を始める", 670, 222, 460, 56, true)) { screen = "入学"; forceCoup = false; unlocked = store.Encounters(); status = ""; }
        if (ui.Button("途中から再開", 670, 294, 460, 56, enabled: store.HasSave)) OpenCampaign(store.Load());
        if (ui.Button("卒業アルバム", 670, 366, 460, 56))
        { showAchievements = false; graduations = store.Albums(); earned = store.Achievements(); albumPage = scroll = 0; screen = "卒業記録"; status = ""; }
        if (ui.Button("戦闘テスト", 670, 438, 460, 56)) { screen = "競技テスト"; status = ""; }
        if (ui.Button("終了", 670, 520, 200)) exit = true;
    }

    void Enrollment()
    {
        Header("出生届");
        Panel(196, 130, 888, 452);
        ui.Text("新しい人生", 236, 164, 32);
        Rule(236, 216, 800);
        ui.Text("氏名", 236, 255, 20);
        if (ui.Button(name.Length == 0 ? "クリックして名前を入力" : name, 395, 242, 610, 50)) EditName();
        ui.Text("性別", 236, 335, 20);
        for (int i = 0; i < C.Genders.Length; i++)
            if (ui.Button(C.Genders[i], 395 + i * 166, 322, 156, 48, gender == C.Genders[i])) gender = C.Genders[i];
        if (unlocked.Contains(Coup.Definition.Id))
        {
            if (ui.Button(forceCoup ? "事件設定　クーデター確定" : "事件設定　通常抽選",395,396,440,48,forceCoup))
                forceCoup = !forceCoup;
        }
        else ui.Text("生い立ち・才能・超常性は出生時に決まります。", 236, 417, 19, Muted);
        if (ui.Button("表紙へ", 236, 490, 144)) screen = "表紙";
        if (ui.Button("人生を始める", 784, 480, 220, 54, true, !string.IsNullOrWhiteSpace(name)))
            StartCampaign();
    }

    void EditName()
    {
        using var form = new Form { Text = "出生届　氏名", ClientSize = new(380, 108),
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
        observedArena = null; preparation = null;
        browseProfile = false;
        scroll = subScroll = 0;
        clock.Set(Pace.Manual);
        review = displayed = -1;
        reveal = false;
        status = "";
        journalWeek = -1;
        tab = "週間手帳";
        screen = "在学";
        if (W.Record != null && W.Diary.Unread == null) Graduate();
    }

    void Graduate()
    {
        record = W.Record!;
        clock.Set(Pace.Manual);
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
        if(W.Admission!=AdmissionPhase.Enrolled || browseProfile) { AdmissionDesk(); return; }
        if (W.BattleScreen != BattleScreen.None)
        {
            if (W.BattleScreen == BattleScreen.Running) ArenaView(sim!.CurrentArena, false);
            else ResultView(W.Battles[^1], W, false);
            return;
        }
        OmitReadings();
        if (W.Record != null && W.Diary.Unread == null && review < 0) { Graduate(); return; }
        var diary = W.Diary;
        var entry = review >= 0 ? diary.Entries[review] : diary.Unread;
        Header(entry == null ? $"週間手帳　{WeekReport.Date(LatestWeek)}" : WeekReport.Date(entry.Week));
        if (SaveButtons()) return;
        if (entry != null) { ReadScene(entry); return; }
        displayed = -1;
        if (W.Pending is { } choice) { ChoiceScreen(choice); return; }
        for (int i = 0; i < Tabs.Length; i++)
            if (ui.Button(Tabs[i], 30 + i * 130, 99, 122, primary: tab == Tabs[i]))
            { tab = Tabs[i]; scroll = subScroll = 0; journalWeek = -1; clock.Reset(); }
        switch (tab)
        {
            case "週間手帳": WeekDesk(); break;
            case "施設": Facilities(); break;
            case "能力": Abilities(); break;
            case "交友": Relationships(); break;
            case "競技記録": Battles(); break;
            default: DebugView(); break;
        }
        if (review < 0 && !browseProfile) WeekTransport();
    }

    bool SaveButtons()
    {
        if (ui.Button("保存", 1002, 99, 86))
        { storage.Save(W); status = "この時点の手帳を保存しました。"; }
        if (ui.Button("保存して表紙へ", 1098, 99, 150))
        { storage.Save(W); clock.Set(Pace.Manual); status = ""; screen = "表紙"; return true; }
        return false;
    }

    void ChoiceScreen(Choice choice)
    {
        W.Diary.OpenSeparateChoice(W.ChoiceStops);
        Preparation(choice);
    }

    static string Rank(Student s) => s.Organization == 0 ? "—" : C.Ranks[s.Rank];
    static string LogLine(LogEntry e) => e.Week == 0 ? $"入学　{e.Text}" : $"{(e.Week - 1) / 52 + 1}年{(e.Week - 1) % 52 + 1:00}週　{e.Text}";
}
