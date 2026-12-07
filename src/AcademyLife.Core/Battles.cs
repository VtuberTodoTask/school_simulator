namespace AcademyLife.Core;

public interface IBattleResolver
{
    BattleResult Resolve(WorldState world, BattleRequest request);
}

public sealed class NumericalBattle : IBattleResolver
{
    public BattleResult Resolve(WorldState w, BattleRequest request)
    {
        if (request.Teams.Length != 2 || request.Teams.Any(t => t.Length is < 1 or > 4) ||
            request.Teams.SelectMany(t => t).Distinct().Count() != request.Teams.Sum(t => t.Length))
            throw new ArgumentException("各チームは1〜4人、重複出場はできません。");
        var rng = new RandomStream { State = request.MapSeed };
        List<Performance> results = [];
        double[] score = new double[2];
        for (int t = 0; t < 2; t++)
        {
            var captain = w.Students[request.Captains[t]];
            var order = captain.Id == w.PlayerId ? request.Command : (Strategy)rng.Index(5);
            foreach (int id in request.Teams[t])
            {
                var s = w.Students[id];
                var own = id == w.PlayerId ? request.Personal : (Strategy)rng.Index(5);
                double trust = w.FindRelation(id, captain.Id)?.Trust ?? 0;
                bool obey = id != captain.Id && order != Strategy.自律 &&
                    rng.Chance((captain.Skills[15] + trust + s.Discipline) / 260);
                var used = obey ? order : own;
                int specialty = used switch
                {
                    Strategy.攻撃重視 => 8, Strategy.生存重視 => 11, Strategy.支援重視 => 14,
                    Strategy.目標重視 => 12, _ => 9
                };
                double points = s.Skills.Skip(8).Average() * 0.5 + s.Skills[specialty] * 0.5 +
                    trust / 12 + rng.Unit() * 32 + (obey ? 3 : 0);
                int injury = 0;
                if (!request.Match && rng.Chance(Catalog.Rules.InjuryChance * (used == Strategy.生存重視 ? 0.6 : 1)))
                    injury = rng.Pick(new[] { 1, 1, 1, 3, 3, 6 });
                results.Add(new(id, used, obey, points, injury, 1 + rng.Index(3)));
                score[t] += points;
            }
        }
        return new(request, score[0] >= score[1] ? 0 : 1, results);
    }
}

public sealed partial class Simulation
{
    BattleRequest? MakeBattle(Student[] active)
    {
        if ((World.Weeks + 1) % Rules.BattleInterval != 0) return null;
        var teams = new int[2][];
        int size = 1 + R.Index(4);
        for (int school = 0; school < 2; school++)
        {
            teams[school] = active.Where(s => s.School == school && s.Recovery == 0 && s.Health >= 50)
                .Select(s => (s.Id, Priority: R.Unit() * 9 + s.Policy.Training * 0.45 + (s.Organization == 3 ? 1 : 0)))
                .OrderByDescending(x => x.Priority).Take(size).Select(x => x.Id).ToArray();
            size = Math.Min(size, teams[school].Length);
            if (size == 0) return null;
        }
        teams[0] = teams[0].Take(size).ToArray();
        bool match = !R.Chance(Rules.ConflictChance * (1.3 - World.SchoolRelations / 160.0));
        return new(World.Weeks + 1, match, R.Next(), teams, Strategy.自律, Strategy.自律,
            teams.Select(t => t.MaxBy(id => World.Students[id].Skills[15])).ToArray());
    }

    void ResolveBattle(BattleRequest request)
    {
        var result = resolver.Resolve(World, request);
        World.Battles.Add(result);
        foreach (var p in result.Performances)
        {
            var s = World.Students[p.Student];
            var before = s.Id == World.PlayerId ? PublicSnapshot.Capture(World, all: true) : null;
            bool won = request.Teams[result.Winner].Contains(s.Id);
            s.Wins += won ? 1 : 0;
            s.Fame = Bound(s.Fame + (won ? 5 : 2));
            Grow(s, 8 + R.Index(8), Life.BattleGrowth);
            var team = request.Teams.First(t => t.Contains(s.Id));
            foreach (int mate in team.Where(id => id != s.Id))
            {
                var link = World.Link(s.Id, mate);
                link.Trust = Bound(link.Trust + p.TrustGain);
                link.LastWeek = request.Week;
            }
            if (s.Id == World.PlayerId)
            {
                var rival = World.Students[request.Captains[1 - s.School]];
                string kind = request.Match ? "交流試合" : "学園間戦闘";
                Observe(won ? "score-win" : "score-loss", rival,
                    detail: $"今日の{kind}の相手は、{rival.Name}が率いる{Campus.Academies[rival.School].Name}だった。",
                    changes: Measure(before, kind, all: true));
                World.Log($"{(request.Match ? "交流試合" : "学園間戦闘")}で{(won ? "勝利" : "敗北")}。回復期間 {p.Recovery}週。");
            }
            if (p.Recovery > 0)
            {
                var prior = s.Id == World.PlayerId ? PublicSnapshot.Capture(World) : null;
                s.Recovery = p.Recovery;
                s.Health = Bound(s.Health - 4 * p.Recovery);
                if (s.Id == World.PlayerId) Observe("infirmary", changes: Measure(prior, "戦闘で負傷"));
            }
        }
    }
}
