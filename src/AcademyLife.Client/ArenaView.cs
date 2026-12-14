using System.Numerics;
using AcademyLife.Core;
using Raylib_cs;
using static AcademyLife.Client.Paper;
using Color = Raylib_cs.Color;

namespace AcademyLife.Client;

internal sealed partial class JournalApp
{
    static readonly string[] SkillNotes = ["学業・配役の適性","競技開始時の最大HP","生活・課外活動","待機からの復帰",
        "交友・交流活動","対人活動","組織活動","指示が伝わる確率","タグの命中率","初動と行動間隔",
        "移動間隔","受けるタグの減点","判断のばらつき","相手を認識する範囲","仲間の回復量","指示が伝わる確率"];
    static readonly Color Coral = new(161, 71, 63, 255), Rose = new(245, 222, 213, 255);
    Choice? preparation;
    int selectedPlan, speed = 1, resultPerson, changeScroll;
    bool arenaPaused, skipAfterIntro;
    Arena? observedArena;
    double accumulator;
    static string TeamName(int team) => team == 0 ? "青組" : "紅組";
    static Color TeamColor(int team) => team == 0 ? Teal : Coral;

    void Preparation(Choice choice)
    {
        if (W.StagedBattle is not { } b || choice.Kind is not ("command" or "strategy"))
        {
            ui.Text(choice.Text, 40, 210, 21);
            for (int i = 0; i < choice.Options.Length; i++)
                if (ui.Button(choice.Options[i], 40 + i * 235, 462, 225)) sim!.Answer(i);
            Transport("legacy-choice", "回答", () => { }, blocked: "回答待ち");
            return;
        }
        bool command = choice.Kind == "command";
        if (preparation != choice) { preparation = choice; selectedPlan = (int)(command ? b.Command : b.Personal); }
        ui.Text($"{b.Event}　／　{(b.Match ? "試合" : "戦闘")}", 32, 104, 23, Teal);
        ui.Text(b.Reason, 34, 148, 17);
        ui.Text("相手組全員がHPゼロで勝利。60秒で残存人数、次に合計HPを比較。同値は引き分け。", 34, 178, 17, Muted);
        for (int team = 0; team < 2; team++)
        {
            int x = 28 + team * 623;
            Panel(x, 217, 600, 276);
            ui.Text(TeamName(team) + (b.Teams[team].Contains(W.PlayerId) ? "　あなたの組" : ""), x + 15, 229, 21, TeamColor(team));
            for (int i = 0; i < b.Teams[team].Length; i++)
            {
                int id = b.Teams[team][i], y = 258 + i * 58;
                var p = W.Students[id];
                var history = W.Battles.SelectMany(m => m.Performances).Where(m => m.Student == id).ToArray();
                ui.Text($"{(id == W.PlayerId ? "★ " : "")}{Fit(p.Name, 14)}　{(id == b.Captains[team] ? "指揮官" : "")}　{history.Length}戦 {p.Wins}勝　累計命中 {history.Sum(m => m.Hits)}", x + 15, y, 16);
                string[] labels = ["射", "反", "機", "防", "戦", "索", "支", "指"];
                ui.Text(string.Join("　", labels.Select((label, k) => label + p.Skills[k + 8].ToString("0"))), x + 15, y + 19, 15, Muted);
                ui.Text($"体力 {p.Skills[1]:0}　精神 {p.Skills[3]:0}　統率 {p.Skills[7]:0}　健康 {p.Health:0}　疲労 {p.Fatigue:0}", x + 15, y + 37, 14, Muted);
            }
        }
        ui.Text(command ? $"部隊方針を選択　／　個人方針 {b.Personal}" : "個人方針を選択", 35, 509, 20);
        for (int i = 0; i < choice.Options.Length; i++)
            if (ui.Button(choice.Options[i], 32 + 153 * i, 548, 143, 42, i == selectedPlan)) selectedPlan = i;
        if (ui.Button(command || !b.Captains.Contains(W.PlayerId) ? "競技開始" : "部隊方針へ", 976, 542, 268, 51, true))
        { sim!.Answer(selectedPlan, watchBattle: true); preparation = null; return; }
        Transport("arena-plan-" + choice.Kind, "回答", () => { }, blocked: "競技方針の確認待ち");
    }

    void DrawBoard(Arena arena, WorldState world)
    {
        const int left = 32, top = 143, size = 26;
        for (int cell = 0; cell < arena.Map.Tiles.Length; cell++)
        {
            int x = left + cell % ArenaMap.Width * size, y = top + cell / ArenaMap.Width * size;
            var tile = arena.Map.Tiles[cell];
            Box(x, y, size - 1, size - 1, tile switch { Tile.Block => Muted, Tile.Shield => Mint, _ => White });
            if (tile == Tile.Shield) Box(x + 7, y + 17, 12, 3, Teal);
        }
        Vector2 Position(ArenaPlayer p)
        {
            Vector2 Center(int c) => new(left + (c % ArenaMap.Width + .5f) * size, top + (c / ArenaMap.Width + .5f) * size);
            float mix = (float)Math.Clamp((arena.Tick - p.MoveTick + accumulator * Arena.TicksPerSecond) / 1.0, 0, 1);
            return Vector2.Lerp(Center(p.Previous), Center(p.Cell), mix);
        }
        foreach (var signal in arena.Signals.AsEnumerable().Reverse().TakeWhile(s => arena.Tick - s.Tick < 3))
        {
            var from = arena.Players.First(p => p.Id == signal.From);
            var to = arena.Players.First(p => p.Id == signal.To);
            var color = signal.Action == ArenaAction.支援 ? Teal : signal.Amount == 0 ? Line : Gold;
            Raylib.DrawLineEx(Position(from), Position(to), signal.Amount == 0 ? 1 : 3, color);
            if (signal.Amount > 0) Raylib.DrawCircleLinesV(Position(to), 14, color);
        }
        foreach (var p in arena.Players.OrderBy(p => p.Hp > 0))
        {
            var pos = Position(p); int x = (int)pos.X, y = (int)pos.Y;
            if (p.Hp == 0) { Raylib.DrawLine(x - 5, y - 5, x + 5, y + 5, Muted); Raylib.DrawLine(x - 5, y + 5, x + 5, y - 5, Muted); continue; }
            Raylib.DrawCircle(x, y, 8, TeamColor(p.Team));
            if (p.Id == world.PlayerId) { Raylib.DrawCircleLines(x, y, 11, Gold); Raylib.DrawCircleLines(x, y, 12, Gold); }
            Box(x - 12, y - 14, 24, 3, Line); Box(x - 12, y - 14, 24 * p.Hp / p.MaxHp, 3, TeamColor(p.Team));
            string label = Fit(p.Person.Name.Split(' ')[0], 5);
            ui.Text(label, Math.Clamp(x - 12, left, left + 24 * size - 52), y + 7, 12, Ink);
        }
    }

    void ArenaView(Arena arena, bool lab)
    {
        var world = lab ? labWorld! : W;
        if (observedArena != arena)
        {
            observedArena = arena; accumulator = 0; arenaPaused = false;
            speed = !lab && clock.Mode is Pace.Fast or Pace.Skip ? 4 : 1;
            skipAfterIntro = !lab && clock.Mode == Pace.Skip;
        }
        Header(arena.Request.Event);
        if (!lab && SaveButtons()) return;
        ui.Text($"{(arena.Request.Match ? "試合" : "戦闘")}　{arena.Seconds:00.0} / 60 秒　　{(arenaPaused ? "一時停止中" : speed + "倍速")}", 32, 101, 21, Blue);
        DrawBoard(arena, world);
        if (lab) ui.Text("名前を選ぶと行動理由と往復履歴を表示します。", 687, 106, 17, Teal);
        Panel(676, 143, 577, 468);
        for (int t = 0; t < 2; t++)
        {
            int x = 693 + t * 281;
            ui.Text(TeamName(t) + "　" + arena.Orders[t], x, 158, 21, TeamColor(t));
            int i = 0;
            foreach (var p in arena.Players.Where(p => p.Team == t))
            {
                int y = 202 + i++ * 46;
                if (lab) LabParticipant(p, x, y);
                else ui.Text((p.Id == world.PlayerId ? "★ " : "") + Fit(p.Person.Name, 12), x, y, 17);
                ui.Text($"HP {p.Hp}/{p.MaxHp}　{p.Action}　{p.Used}", x, y + 21, 15, p.Hp == 0 ? Muted : TeamColor(t));
            }
        }
        Rule(694, 399, 534);
        if (lab && labFocus is int selectedId)
        {
            var selected = arena.Players.Single(p => p.Id == selectedId);
            ui.Text($"行動記録　{selected.Person.Name}", 694, 411, 19, TeamColor(selected.Team));
            if (ui.Button("競技ログへ", 1104, 405, 128, 29)) labFocus = null;
            MovementDetails(selected, 694, 442, 7);
        }
        else
        {
            ui.Text("競技ログ", 694, 411, 19);
            int line = 0;
            foreach (var s in arena.Signals.TakeLast(6))
            {
                string outcome = s.Action == ArenaAction.支援 ? $"支援 +{s.Amount}" : s.Amount == 0 ? "回避" : $"命中 {s.Amount}";
                ui.Text($"{s.Tick / 5.0:00.0}　{world.Students[s.From].Name} → {world.Students[s.To].Name}　{outcome}{(s.Out ? "・戦闘不能" : "")}",
                    694, 441 + line++ * 25, 15);
            }
        }
        Box(34, 622, 12, 12, Muted);
        ui.Text("障害物", 54, 619, 16, Muted);
        Box(136, 622, 16, 12, Mint); Box(140, 629, 8, 2, Teal);
        ui.Text("遮蔽マス", 160, 619, 16, Muted);
        Raylib.DrawCircleLines(278, 628, 7, Gold);
        ui.Text("自分", 293, 619, 16, Muted);
        if (ui.Button(arenaPaused ? "再開" : "一時停止", 34, 646, 128, 40)) { arenaPaused = !arenaPaused; skipAfterIntro = false; }
        int bx = 178;
        foreach (int n in new[] { 1, 2, 4 })
        {
            if (ui.Button(n + "倍速", bx, 646, 100, 40, speed == n)) { speed = n; skipAfterIntro = false; }
            bx += 110;
        }
        bool skip = ui.Button("結果までスキップ", 973, 641, 270, 48, true);
        if (!arenaPaused)
        {
            accumulator += Math.Min(.25, Raylib.GetFrameTime()) * speed;
            while (accumulator >= 1.0 / Arena.TicksPerSecond && !arena.Finished)
            { arena.Step(); accumulator -= 1.0 / Arena.TicksPerSecond; }
        }
        if (!skip && !arena.Finished && !(skipAfterIntro && arena.Seconds >= 4)) return;
        if (lab) FinishLab(arena.Finish());
        else sim!.CompleteArena();
        resultPerson = world.PlayerId; changeScroll = 0; clock.Reset();
    }

    void ResultView(BattleResult r, WorldState world, bool lab)
    {
        Header(r.Request.Event + "　結果");
        if (!lab && SaveButtons()) return;
        ui.Text($"{r.Outcome}　／　{r.Seconds:0.0} 秒", 32, 104, 24, Teal);
        if (!r.Performances.Any(p => p.Student == resultPerson)) resultPerson = world.PlayerId;
        Panel(30, 157, 643, 439);
        int row = 0;
        foreach (var p in r.Performances)
        {
            int t = Array.FindIndex(r.Request.Teams, g => g.Contains(p.Student));
            if (ui.Button($"{TeamName(t)}　{world.Students[p.Student].Name}　評価 {p.Points:0.0}　残HP {p.Hp}",
                43, 170 + row++ * 51, 614, 42, p.Student == resultPerson)) { resultPerson = p.Student; changeScroll = movementScroll = 0; }
        }
        Panel(690, 157, 559, 439);
        var selected = r.Performances.FirstOrDefault(p => p.Student == resultPerson) ?? r.Performances[0];
        ui.Text(world.Students[selected.Student].Name + "　個人成績", 707, 175, 24);
        ui.Text($"与ダメージ {selected.Damage}　被ダメージ {selected.Received}　撃破 {selected.Knockouts}", 707, 222, 18);
        ui.Text($"攻撃 {selected.Attacks}　命中 {selected.Hits}　支援 {selected.Supports}　移動 {selected.Steps}マス", 707, 256, 17);
        ui.Text($"生存 {selected.Survival:0.0}秒　服従 {selected.Obeyed}回　不服従 {selected.Declined}回", 707, 289, 17);
        ui.Text(selected.Recovery == 0 ? "負傷なし" : $"負傷　回復まで {selected.Recovery}週", 707, 321, 17);
        Rule(707, 359, 520);
        if (lab)
        {
            if (ui.Button(reviewMovement ? "前回との比較へ" : "行動・往復履歴へ", 1029, 367, 199, 35))
            { reviewMovement = !reviewMovement; movementScroll = 0; }
            ui.Text(reviewMovement ? "行動記録" : "前回との比較", 707, 379, 20);
            if (reviewMovement) MovementDetails(labArena!.Players.Single(p => p.Id == selected.Student), 707, 414, 7);
            else if (previousLab?.Performances.FirstOrDefault(p => p.Student == selected.Student) is { } old)
            {
                ui.Text($"評価 {old.Points:0.0} → {selected.Points:0.0}　命中 {old.Hits} → {selected.Hits}", 707, 424, 18);
                ui.Text($"移動 {old.Steps} → {selected.Steps}　支援 {old.Supports} → {selected.Supports}", 707, 458, 18);
            }
            else ui.Text("同じ参加者の次回の成績と比較できます。", 707, 426, 17, Muted);
            if (ui.Button("条件設定に戻る", 966, 626, 276, 56, true)) { labResult = null; labArena = null; }
        }
        else
        {
            ui.Text("競技後の変化", 707, 378, 20);
            var lines = r.Changes.GetValueOrDefault(selected.Student)?.Select(c => c.Describe() + "　" + c.Cause) ?? [];
            ui.Lines(lines, 707, 414, 520, 6, ref changeScroll, 17);
            Transport("result-" + r.Request.Week, "週間手帳", () => sim!.LeaveBattleResult(),
                minimum: Math.Max(2, clock.Mode == Pace.Auto ? timings.ResultSeconds : timings.FastResultSeconds));
        }
    }
}
