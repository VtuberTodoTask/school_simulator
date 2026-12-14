using AcademyLife.Core;
using static AcademyLife.Client.Paper;

namespace AcademyLife.Client;

internal sealed partial class JournalApp
{
    WorldState? labWorld;
    Arena? labArena;
    BattleResult? labResult, previousLab, lastLab;
    ulong labSeed = 42;
    int[] labSize = [4, 4];
    Strategy[] labOrders = [Strategy.目標重視, Strategy.支援重視];
    readonly Dictionary<int, Strategy> labPersonal = [];
    readonly Dictionary<int, int> labTrust = [];
    bool labMatch = true;
    int? labFocus;
    int movementScroll;
    bool reviewMovement;
    int LabId(int team, int member) => team * 30 + member;

    void LabScreen()
    {
        if (labWorld == null)
        {
            labWorld = Simulation.Enroll(17, "試験生", "その他").World;
            labWorld.PlayerId = LabId(0, 0);
            for (int t = 0; t < 2; t++)
                for (int i = 0; i < 4; i++)
                { int id = LabId(t, i); labPersonal[id] = Strategy.自律; labTrust[id] = 30; }
        }
        if (labResult != null) { ResultView(labResult, labWorld, true); return; }
        if (labArena != null) { ArenaView(labArena, true); return; }
        Header("戦闘テスト");
        if (ui.Button("表紙へ", 1100, 100, 146)) screen = "表紙";
        ui.Text($"マップseed　{labSeed}　／　{(labMatch ? "試合" : "戦闘")}　／　{labSize[0]} 対 {labSize[1]}", 40, 116, 24, Blue);
        for (int t = 0; t < 2; t++)
        {
            int x = 32 + t * 620;
            Panel(x, 180, 598, 348);
            ui.Text($"{TeamName(t)}　指示 {labOrders[t]}", x + 17, 200, 22, TeamColor(t));
            for (int i = 0; i < labSize[t]; i++)
            {
                int id = LabId(t, i), y = 254 + i * 61;
                var p = labWorld.Students[id];
                ui.Text($"{p.Name}　{(i == 0 ? "指揮官" : "")}　{labPersonal[id]}", x + 17, y, 18);
                ui.Text($"射撃 {p.Skills[8]:0}　機動 {p.Skills[10]:0}　支援 {p.Skills[14]:0}　指揮 {p.Skills[15]:0}　味方信頼 {labTrust[id]}", x + 17, y + 25, 16, Muted);
            }
        }
        if (lastLab != null) ui.Text($"前回　seed {lastLab.Request.MapSeed}　{lastLab.Outcome}　{lastLab.Seconds:0.0}秒", 42, 557, 20);
        if (ui.Button("条件を編集", 40, 625, 235, 53)) EditLab();
        if (ui.Button("この条件で開始", 951, 625, 292, 53, true))
        {
            int[][] teams = [.. Enumerable.Range(0, 2).Select(t => Enumerable.Range(0, labSize[t]).Select(i => LabId(t, i)).ToArray())];
            foreach (var team in teams)
                foreach (int a in team)
                    foreach (int b in team.Where(b => b != a)) labWorld.Link(a, b).Trust = labTrust[a];
            var request = new BattleRequest(0, labMatch, labSeed, teams, Strategy.自律, Strategy.自律, teams.Select(t => t[0]).ToArray(),
                "テストコート", "設定した参加者で比較する。", TeamOrders: [.. labOrders], PersonalPolicies: new(labPersonal));
            labArena = new(labWorld, request);
            labFocus = null;
            reviewMovement = false;
            movementScroll = 0;
        }
    }

    void FinishLab(BattleResult result)
    {
        previousLab = lastLab; lastLab = labResult = result;
        movementScroll = 0;
    }

    void LabParticipant(ArenaPlayer p, int x, int y)
    {
        string name = (p.Id == labWorld!.PlayerId ? "★ " : "") + Fit(p.Person.Name, 8);
        if (p.Loops.Count > 0) name += $"　往復 {p.Loops.Count}";
        if (ui.Button(name, x, y - 5, 260, 25, p.Id == labFocus))
        {
            labFocus = p.Id == labFocus ? null : p.Id;
            movementScroll = 0;
        }
    }

    static string LabCell(int? at) => at is int c ? $"({c % ArenaMap.Width}, {c / ArenaMap.Width})" : "なし";

    void MovementDetails(ArenaPlayer p, int x, int y, int rows)
    {
        string target = p.TargetId is int id ? labWorld!.Students[id].Name : "なし";
        static string Time(int tick) => $"{tick / (double)Arena.TicksPerSecond:0.0}秒";
        IEnumerable<string> Lines()
        {
            yield return $"目的　{p.Objective}　　設定 {Time(p.GoalTick)}　　停滞 {Time(p.NoProgressTicks)}";
            yield return $"移動先　{LabCell(p.Destination)}　　対象　{target}";
            yield return $"理由　{p.Reason}";
            yield return "直近　" + string.Join(" → ", p.RecentCells.TakeLast(4).Select(c => LabCell(c)));
            yield return $"往復・循環の検出　{p.Loops.Count}件　（新しい順）";
            foreach (var loop in p.Loops.Reverse())
            {
                string change = loop.Redirected is int cell ? LabCell(cell) + "へ変更" : "別の行動を選択";
                yield return $"{Time(loop.Tick)}　{loop.Period}歩周期　{LabCell(loop.From)} → {LabCell(loop.Rejected)} を中止　{change}";
            }
        }
        ui.Lines(Lines(), x, y, 525, rows, ref movementScroll, 15);
    }

    void EditLab()
    {
        using var f = new Form
        {
            Text = "競技条件",
            ClientSize = new(1120, 546),
            StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            TopMost = true,
            AutoScroll = true
        };
        void LabelAt(string value, int x, int y, int width) => f.Controls.Add(new Label { Text = value, Left = x, Top = y, Width = width });
        NumericUpDown Number(int x, int y, int width, decimal low, decimal high, decimal value)
        {
            var n = new NumericUpDown { Left = x, Top = y, Width = width, Minimum = low, Maximum = high, Value = value };
            f.Controls.Add(n); return n;
        }
        LabelAt("マップseed", 14, 20, 80);
        var seed = Number(100, 16, 188, 0, ulong.MaxValue, labSeed);
        var match = new CheckBox { Text = "試合（負傷なし）", Left = 315, Top = 17, Width = 175, Checked = labMatch };
        f.Controls.Add(match);
        var sizes = new NumericUpDown[2];
        var orders = new ComboBox[2];
        for (int t = 0; t < 2; t++)
        {
            int x = 14 + 460 * t;
            LabelAt(TeamName(t) + " 人数", x, 61, 75); sizes[t] = Number(x + 80, 56, 55, 1, 4, labSize[t]);
            LabelAt("指揮官の指示", x + 150, 61, 100);
            orders[t] = new ComboBox { Left = x + 250, Top = 56, Width = 150, DropDownStyle = ComboBoxStyle.DropDownList };
            orders[t].Items.AddRange(Enum.GetNames<Strategy>()); orders[t].SelectedIndex = (int)labOrders[t]; f.Controls.Add(orders[t]);
        }
        LabelAt("各組の上から指定人数が出場。先頭が指揮官。能力・性格・味方への信頼は0〜100。", 14, 108, 1050);
        var grid = new DataGridView
        {
            Left = 14,
            Top = 141,
            Width = 1092,
            Height = 309,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        f.Controls.Add(grid);
        grid.Columns.Add("name", "参加者"); grid.Columns[0].ReadOnly = true; grid.Columns[0].FillWeight = 185;
        grid.Columns.Add(new DataGridViewComboBoxColumn { Name = "policy", HeaderText = "個人方針", DataSource = Enum.GetNames<Strategy>(), FillWeight = 150 });
        foreach (string title in C.Skills.Skip(8).Concat(["規律", "社交性", "野心", "味方信頼"])) grid.Columns.Add(title, title);
        foreach (DataGridViewColumn column in grid.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
        for (int row = 0; row < 8; row++)
        {
            int id = LabId(row / 4, row % 4); var p = labWorld!.Students[id];
            grid.Rows.Add([TeamName(row/4)+" "+p.Name,labPersonal[id].ToString(),..p.Skills.Skip(8).Select(v=>(object)(int)v),
                p.Discipline,p.Sociability,p.Ambition,labTrust[id]]);
        }
        var error = new Label { Top = 465, Left = 18, Width = 800 }; f.Controls.Add(error);
        var ok = new System.Windows.Forms.Button { Text = "適用", Left = 965, Top = 479, Width = 140, Height = 41 }; f.Controls.Add(ok);
        ok.Click += (_, _) =>
        {
            grid.EndEdit();
            int[,] numbers = new int[8, 12];
            for (int row = 0; row < 8; row++)
                for (int col = 0; col < 12; col++)
                    if (!int.TryParse(grid.Rows[row].Cells[col + 2].Value?.ToString(), out numbers[row, col]) || numbers[row, col] is < 0 or > 100)
                    { error.Text = $"{row + 1}行目の{grid.Columns[col + 2].HeaderText}を0〜100の整数で入力してください。"; return; }
            labSeed = (ulong)seed.Value; labMatch = match.Checked;
            for (int t = 0; t < 2; t++) { labSize[t] = (int)sizes[t].Value; labOrders[t] = (Strategy)orders[t].SelectedIndex; }
            for (int row = 0; row < 8; row++)
            {
                int id = LabId(row / 4, row % 4); var p = labWorld!.Students[id];
                for (int k = 0; k < 8; k++) p.Skills[k + 8] = numbers[row, k];
                p.Discipline = numbers[row, 8]; p.Sociability = numbers[row, 9]; p.Ambition = numbers[row, 10]; labTrust[id] = numbers[row, 11];
                labPersonal[id] = Enum.Parse<Strategy>((string)grid.Rows[row].Cells[1].Value!);
            }
            f.DialogResult = DialogResult.OK;
        };
        f.ShowDialog();
    }
}
