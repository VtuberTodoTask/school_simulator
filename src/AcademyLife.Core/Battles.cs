namespace AcademyLife.Core;

public interface IBattleResolver
{
    BattleResult Resolve(WorldState world, BattleRequest request);
    Arena? Start(WorldState world, BattleRequest request) => null;
}

public sealed partial class Simulation
{
    static readonly (string Title, string Reason)[] Fixtures = [
        ("入学時の実力測定試合", "新入生の合同測定。新入生名簿から二組を編成した。"),
        ("体育授業での試合", "体育の実技で担当校の受講生を二組に分ける。"),
        ("自主訓練試合", "放課後の練習枠に、訓練を希望する生徒が集まった。"),
        ("戦術競技部の練習試合", "部活動日に競技部員が組を分けて練習する。"),
        ("学園内大会", "学内大会の週。校内エントリーから二組を編成する。"),
        ("学園代表選考", "代表選考会で、能力とこれまでの実績をもとに招集された。"),
        ("学園間対抗戦", "両校の年間対抗戦。各校が交流競技の代表を送り出す。"),
        ("風紀委員会の活動", "風紀当番と相手校の当番が競技区の使用権を争う。"),
        ("学園間の小競り合い", "両校の競技区の使用時間が重なり、臨時の対戦が組まれた。")
    ];

    BattleRequest? MakeBattle(Student[] active)
    {
        var w = World;
        int week = w.Week;
        int kind;
        if (Now == 1) kind = 0;
        else if (week == 20) kind = 4;
        else if (week == 30) kind = 5;
        else if (week == 36) kind = 6;
        else if (R.Chance(.13 + .01 * w.Player.Policy.Training)) kind = R.Weighted([0, 5, 4, 3, 0, 0, 0, 2, 1 + (100 - w.SchoolRelations) / 22]);
        else return null;
        int school = kind == 0 ? w.Player.School : R.Index(2);
        var eligible = active.Where(s => s.Recovery == 0 && s.Health >= 50 &&
            (kind >= 6 || s.School == school) && (kind != 0 || s.Grade == 1) &&
            (kind != 3 || s.Organization == 3) && (kind != 7 || s.Organization == 2)).ToArray();
        double Priority(Student s)
        {
            double points = R.Unit() * 10 + s.Policy.Training * .8;
            points += s.Profile.Affinity(1)*.7 + s.Talent[10] + s.Profile.Order/140.0;
            if (kind == 0 && s.Id == w.PlayerId) points += 100;
            if (kind == 2) points += s.Policy.Training + s.Discipline * .04;
            if (kind is 5 or 6) points += s.Skills.Skip(8).Average() * .14 + s.Fame * .07 + s.Wins * .1;
            if (kind == 5 && s.Id == w.PlayerId && Diary.Flags.Contains("arena-nominee")) points += 3;
            return points;
        }
        var order = eligible.OrderByDescending(Priority).ToArray();
        int size = kind == 0 ? 4 : R.Index(4) + 1;
        int[][] teams;
        if (kind >= 6) teams = [order.Where(s=>s.School==0).Take(size).Select(s=>s.Id).ToArray(),
            order.Where(s=>s.School==1).Take(size).Select(s=>s.Id).ToArray()];
        else teams = [order.Where((_,i)=>i%2==0).Take(size).Select(s=>s.Id).ToArray(),
            order.Where((_,i)=>i%2==1).Take(size).Select(s=>s.Id).ToArray()];
        size = teams.Min(t => t.Length);
        if (size == 0) return null;
        teams = teams.Select(t => t.Take(size).ToArray()).ToArray();
        int[] captains = teams.Select(t => t.MaxBy(id => w.Students[id].Skills[15] + w.Students[id].Skills[7] * .25)).ToArray();
        return new(Now, kind < 7, R.Next(), teams, w.LastStrategy, w.LastCommand, captains, Fixtures[kind].Title, Fixtures[kind].Reason);
    }

    Arena? watching;
    public Arena CurrentArena => World.BattleScreen == BattleScreen.Running
        ? watching ??= resolver.Start(World, World.StagedBattle!) ?? throw new InvalidOperationException("競技を再開できません。")
        : throw new InvalidOperationException("競技は進行していません。");

    public void CompleteArena()
    {
        if (World.BattleScreen != BattleScreen.Running) return;
        ApplyBattle(CurrentArena.Finish());
        watching = null;
        World.StagedBattle = null;
        World.Phase = WeekPhase.Story;
        World.BattleScreen = BattleScreen.Result;
    }

    public void LeaveBattleResult()
    {
        if (World.BattleScreen != BattleScreen.Result) return;
        World.BattleScreen = BattleScreen.None;
        AdvanceWeek();
    }

    void ApplyBattle(BattleResult result)
    {
        var w = World;
        var request = result.Request;
        w.Battles.Add(result);
        foreach (var p in result.Performances)
        {
            var s = w.Students[p.Student];
            var before = PublicSnapshot.Capture(w, all: true, subject: s);
            int side = Array.FindIndex(request.Teams, t => t.Contains(s.Id));
            bool won = result.Winner == side;
            s.Wins += won ? 1 : 0;
            s.Fame = Bound(s.Fame + Math.Min(7, .5 + p.Points / 18 + (won ? 1 : 0)));
            int skill = p.Supports > p.Hits ? 14 : p.Hits > 0 ? 8 : 10;
            Grow(s, skill, Life.BattleGrowth * (.35 + Math.Min(2, p.Points / 35)));
            foreach (int mate in request.Teams[side].Where(id => id != s.Id))
            {
                var link = w.Link(s.Id, mate);
                double aid = result.Assists.Where(a => a.From == mate && a.To == s.Id).Sum(a => a.Amount);
                link.Trust = Bound(link.Trust + p.TrustGain + Math.Min(3, aid / 15));
                link.LastWeek = request.Week;
            }
            var changes = before.Compare(PublicSnapshot.Capture(w, all: true, subject: s), w, request.Event + "・個人評価");
            result.Changes[s.Id] = [.. changes];
            if (s.Id == w.PlayerId)
            {
                w.CurrentReport?.Transactions.AddRange(changes);
                var rival = w.Students[request.Captains[1 - side]];
                Observe(result.Winner < 0 ? "score-draw" : won ? "score-win" : "score-loss", rival,
                    detail: $" {request.Event}。相手組の指揮官は{rival.Name}。個人評価 {p.Points:0.0}。", changes: changes);
                w.Log($"{request.Event}　{result.Outcome}。個人評価 {p.Points:0.0}。");
            }
            if (p.Recovery == 0) continue;
            var prior = PublicSnapshot.Capture(w, subject: s);
            s.Recovery = p.Recovery;
            s.Health = Bound(s.Health - 4 * p.Recovery);
            var injury = prior.Compare(PublicSnapshot.Capture(w, subject: s), w, "競技区での負傷");
            result.Changes[s.Id].AddRange(injury);
            if (s.Id == w.PlayerId)
            {
                w.CurrentReport?.Transactions.AddRange(injury);
                Observe("infirmary", changes: injury);
            }
        }
    }
}
