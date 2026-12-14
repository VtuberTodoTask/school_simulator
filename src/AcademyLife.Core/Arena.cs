namespace AcademyLife.Core;

public record ArenaRules(double HitBase, double Aim, double Reaction, double Mobility, double Defense,
    double Tactics, double Vision, double Aid, double Command, double Leadership, double Stamina,
    double Composure, double Health, double Fatigue, double Trust, double Discipline);

public enum ArenaAction { 移動, 攻撃, 遮蔽, 待機, 支援, 後退, 戦闘不能 }
public enum ArenaObjective { 開始待ち, 中央に集合, 相手を探す, 追跡, 攻撃, 味方の支援, 遮蔽を取る, 距離を取る, 休息, 戦闘不能 }
public record ArenaSignal(int Tick, int From, int To, ArenaAction Action, int Amount, bool Out);
public record ArenaLoop(int Tick, int Period, int From, int Rejected, int? Redirected);

public sealed class ArenaPlayer
{
    public required Student Person { get; init; }
    public int Id => Person.Id;
    public int Team { get; init; }
    public int Cell { get; internal set; }
    public int Previous { get; internal set; }
    public int MoveTick { get; internal set; }
    public int Hp { get; internal set; }
    public int MaxHp { get; init; }
    public ArenaAction Action { get; internal set; } = ArenaAction.待機;
    public Strategy Own { get; init; }
    public Strategy Used { get; internal set; }
    public ArenaObjective Objective { get; private set; }
    public int? Destination { get; private set; }
    public int? TargetId { get; private set; }
    public int GoalTick { get; private set; }
    public string Reason { get; private set; } = "最初の行動を待っている";
    public int NoProgressTicks { get; internal set; }
    public IReadOnlyList<int> RecentCells => cells;
    public IReadOnlyList<ArenaLoop> Loops => loops;
    readonly List<int> cells = [];
    readonly List<ArenaLoop> loops = [];
    internal int Waypoint, ProgressTick, ReplanUntil;
    int consecutiveMoves;
    internal int Ready, Energy = 4, OutTick, Damage, Received, Attacks, Hits, Knockouts, Supports, Obeyed, Declined, Steps;

    internal void Decide(int tick, ArenaObjective objective, string reason, int? target = null, int? goal = null)
    {
        if (Objective != objective || TargetId != target || (target == null && Destination != goal))
            GoalTick = tick;
        Objective = objective;
        Destination = goal;
        TargetId = target;
        Reason = reason;
        if (goal == null)
        {
            consecutiveMoves = 0;
            ProgressTick = tick;
            NoProgressTicks = 0;
        }
    }

    internal void Move(int tick, int next)
    {
        if (cells.Count == 0) cells.Add(Cell);
        if (consecutiveMoves == 0 || !cells.TakeLast(consecutiveMoves + 1).Contains(next)) ProgressTick = tick;
        consecutiveMoves++;
        cells.Add(next);
        if (cells.Count > 13) cells.RemoveAt(0);
        Previous = Cell;
        Cell = next;
        MoveTick = tick;
        Steps++;
        Energy = Math.Min(4, Energy + 1);
    }

    // On a four-connected grid all cycles are even. Check the proposed move
    // before committing a second lap. Intervening non-move actions end a run.
    internal int RepeatedRoute(int proposed)
    {
        for (int n = 2; n <= 6 && 2 * n <= consecutiveMoves + 1; n += 2)
        {
            if (proposed != cells[^n]) continue;
            int i = 1;
            while (i <= n && cells[^i] == cells[^(i + n)]) i++;
            if (i > n) return n;
        }
        return 0;
    }

    internal void Redirect(int tick, int length, int rejected, int? alternative)
    {
        loops.Add(new(tick, length, Cell, rejected, alternative));
        ReplanUntil = tick + Arena.TicksPerSecond * 3;
    }
}

public sealed class ArenaResolver : IBattleResolver
{
    public Arena Start(WorldState world, BattleRequest request) => new(world, request);
    public BattleResult Resolve(WorldState world, BattleRequest request) => Start(world, request).Finish();
}

public sealed class Arena
{
    public const int TicksPerSecond = 5, Limit = 60 * TicksPerSecond;
    public BattleRequest Request { get; }
    public ArenaMap Map { get; }
    public List<ArenaPlayer> Players { get; } = [];
    public List<ArenaSignal> Signals { get; } = [];
    public int Tick { get; private set; }
    public bool Finished { get; private set; }
    public double Seconds => Tick / (double)TicksPerSecond;
    public Strategy[] Orders { get; } = new Strategy[2];
    readonly RandomStream random;
    readonly WorldState world;
    readonly List<Aid> assists = [];
    BattleResult? result;
    static ArenaRules Rules => Catalog.Arena;

    public Arena(WorldState world, BattleRequest request, IReadOnlyDictionary<int,Student>? competitors = null)
    {
        var all = request.Teams.SelectMany(t => t).ToArray();
        if (request.Teams.Length != 2 || request.Teams.Any(t => t.Length is < 1 or > 4) ||
            all.Distinct().Count() != all.Length || all.Any(id => id < 0 || id >= world.Students.Count) ||
            request.Captains.Length != 2 || !request.Teams.Select((t, i) => t.Contains(request.Captains[i])).All(x => x))
            throw new ArgumentException("各組1〜4人と、その組の指揮官を指定してください。");
        this.world = world;
        Request = request;
        Map = new(request.MapSeed);
        random = new() { State = request.MapSeed ^ 0xB136F52DUL };
        for (int team = 0; team < 2; team++)
        {
            var captain = competitors?[request.Captains[team]] ?? world.Students[request.Captains[team]];
            Orders[team] = request.TeamOrders?[team] ?? (captain.Id == world.PlayerId ? request.Command : Preference(captain));
            int index = 0;
            foreach (int id in request.Teams[team])
            {
                var p = competitors?[id] ?? world.Students[id];
                var own = request.PersonalPolicies?.TryGetValue(id, out var policy) == true ? policy :
                    request.TeamStrategies?[team] ?? (id == world.PlayerId ? request.Personal : Preference(p));
                int row = 2 + (index++ * 4) + (4 - request.Teams[team].Length) * 2;
                int cell = row * ArenaMap.Width + (team == 0 ? 1 : ArenaMap.Width - 2);
                int hp = Math.Max(1, (int)Math.Round(52 + p.Skills[1] * Rules.Stamina + p.Health * Rules.Health - p.Fatigue * Rules.Fatigue));
                Players.Add(new()
                {
                    Person = p,
                    Team = team,
                    Cell = cell,
                    Previous = cell,
                    MaxHp = hp,
                    Hp = hp,
                    Own = own,
                    Used = own,
                    Ready = Math.Max(1, (int)Math.Round(7 - p.Skills[9] * Rules.Reaction * 5))
                });
            }
        }
    }

    static Strategy Preference(Student s)
    {
        double[] scores = [s.Curiosity, s.Ambition + s.Skills[8]/3, 100 - s.Ambition + s.Skills[11]/4,
            s.Sociability + s.Skills[14]/3, s.Discipline + s.Skills[12]/4];
        return (Strategy)Array.IndexOf(scores, scores.Max());
    }

    public void Step()
    {
        if (Finished) return;
        Tick++;
        // Rotate first activation; a fixed tick always consumes the same sequence.
        for (int n = 0; n < Players.Count; n++)
        {
            var a = Players[(n + Tick) % Players.Count];
            if (a.Hp > 0 && a.Ready <= Tick) Act(a);
        }
        foreach (var player in Players)
            if (player.Hp > 0) player.NoProgressTicks = Tick - player.ProgressTick;
        Finished = Tick >= Limit || !Players.Any(p => p.Team == 0 && p.Hp > 0) || !Players.Any(p => p.Team == 1 && p.Hp > 0);
    }

    void ChoosePolicy(ArenaPlayer a)
    {
        var p = a.Person;
        var captain = Players.First(m => m.Id == Request.Captains[a.Team]).Person;
        Strategy order = Orders[a.Team];
        a.Used = a.Own;
        if (captain.Id == a.Id && order != Strategy.自律) a.Used = order;
        else if (order != Strategy.自律 && Players.Any(m => m.Id == captain.Id && m.Hp > 0))
        {
            double trust = world.FindRelation(a.Id, captain.Id)?.Trust ?? 0;
            double chance = .08 + trust * Rules.Trust + captain.Skills[15] * Rules.Command +
                captain.Skills[7] * Rules.Leadership + p.Discipline * Rules.Discipline + p.Profile.Order/700.0;
            if (random.Chance(Math.Clamp(chance, .03, .97)) || a.Own == order) { a.Obeyed++; a.Used = order; }
            else a.Declined++;
        }
    }

    void Tag(ArenaPlayer a, ArenaPlayer enemy)
    {
        a.Attacks++; a.Energy--;
        int damage = 0;
        if (random.Chance(Math.Clamp(Rules.HitBase + a.Person.Skills[8] * Rules.Aim, .05, .98)))
        {
            damage = Math.Min(enemy.Hp, Math.Max(1, (int)Math.Round(18 + random.Index(6) -
                enemy.Person.Skills[11] * Rules.Defense - (Map.Tiles[enemy.Cell] == Tile.Shield ? 5 : 0))));
            enemy.Hp -= damage; enemy.Received += damage; a.Hits++; a.Damage += damage;
            if (enemy.Hp == 0)
            {
                a.Knockouts++;
                enemy.Action = ArenaAction.戦闘不能;
                enemy.OutTick = Tick;
                enemy.Decide(Tick, ArenaObjective.戦闘不能, "HPがゼロになった");
            }
        }
        Signals.Add(new(Tick, a.Id, enemy.Id, ArenaAction.攻撃, damage, enemy.Hp == 0));
    }

    void Support(ArenaPlayer a, ArenaPlayer ally)
    {
        int amount = Math.Min(ally.MaxHp - ally.Hp, (int)Math.Max(1, 5 + a.Person.Skills[14] * Rules.Aid));
        ally.Hp += amount; a.Supports++; a.Energy--;
        assists.Add(new(a.Id, ally.Id, amount));
        Signals.Add(new(Tick, a.Id, ally.Id, ArenaAction.支援, amount, false));
    }

    void Act(ArenaPlayer a)
    {
        var p = a.Person;
        ChoosePolicy(a);
        ArenaPlayer? enemy = null, ally = null;
        double need = 0;
        int nearest = int.MaxValue;
        double targetScore = double.PositiveInfinity;
        foreach (var other in Players)
        {
            if (other.Hp <= 0 || a == other) continue;
            int range = ArenaMap.Range(a.Cell, other.Cell);
            if (other.Team != a.Team)
            {
                if (range > 5 + p.Skills[13] * Rules.Vision) continue;
                // Do not switch for a one-cell advantage unless it puts a tag in reach.
                double score = range - (a.TargetId == other.Id ? range > 6 ? 1.1 : .1 : 0);
                if (score < targetScore) { nearest = range; enemy = other; targetScore = score; }
            }
            else if (range <= 4 && other.Hp < other.MaxHp)
            {
                double value = 1 - (double)other.Hp / other.MaxHp + (world.FindRelation(a.Id, other.Id)?.Trust ?? 0) / 400;
                if (ally == null || value + (a.TargetId == other.Id ? .06 : 0) > need + (a.TargetId == ally.Id ? .06 : 0))
                { need = value; ally = other; }
            }
        }
        double lost = 1 - (double)a.Hp / a.MaxHp;
        var neighbors = Map.Neighbors(a.Cell);
        int shield = neighbors.FirstOrDefault(c => Map.Tiles[c] == Tile.Shield, -1);
        var action = ArenaAction.移動;
        double best = nearest > 5 ? 50 : 10;
        double bestStill = double.NegativeInfinity;
        ArenaAction stationary = ArenaAction.待機;
        void Offer(ArenaAction option, double value)
        {
            double jitter = (random.Unit() - .5) * 18 * Math.Max(0, 1 - p.Skills[12] * Rules.Tactics);
            if (option is ArenaAction.攻撃 or ArenaAction.支援 or ArenaAction.待機 && value + jitter > bestStill)
            { bestStill = value + jitter; stationary = option; }
            if (value + jitter > best) { best = value + jitter; action = option; }
        }
        if (enemy != null && nearest <= 5 && a.Energy > 0)
            Offer(ArenaAction.攻撃, 58 + p.Ambition * .12 + (a.Used == Strategy.攻撃重視 ? 24 : 0));
        if (ally != null && a.Energy > 0)
            Offer(ArenaAction.支援, 35 + need * 45 + p.Sociability * .15 + p.Profile.Good*.12 + p.Profile.Affinity(2) + (a.Used == Strategy.支援重視 ? 42 : 0));
        if (enemy != null && shield >= 0 && Map.Tiles[a.Cell] != Tile.Shield && Tick >= a.ReplanUntil)
            Offer(ArenaAction.遮蔽, 33 + lost * 28 + (a.Used == Strategy.生存重視 ? 32 : 0));
        if (enemy != null && nearest <= 4 && lost > .45)
            Offer(ArenaAction.後退, 23 + lost * 42 + (a.Used == Strategy.生存重視 ? 22 : 0));
        if (a.Energy < 4) Offer(ArenaAction.待機, a.Energy == 0 ? 95 : 12 + lost * 16);

        double delay = 6 - p.Skills[9] * Rules.Reaction * 3;
        if (action is ArenaAction.移動 or ArenaAction.遮蔽 or ArenaAction.後退)
            action = Navigate(a, enemy, action, shield, stationary);
        a.Action = action;
        switch (action)
        {
            case ArenaAction.攻撃:
                a.Decide(Tick, ArenaObjective.攻撃, "相手がタグの届く範囲に入った", enemy!.Id);
                Tag(a, enemy!);
                break;
            case ArenaAction.支援:
                a.Decide(Tick, ArenaObjective.味方の支援, "近くの味方のHPが減っている", ally!.Id);
                Support(a, ally!);
                break;
            case ArenaAction.待機:
                a.Decide(Tick, ArenaObjective.休息, a.Energy < 4 ? "エネルギーを回復する" : "行き先を選び直すため待機");
                a.Energy = 4;
                delay = Math.Max(2, delay - p.Skills[3] * Rules.Composure);
                break;
            default:
                delay = 5 - p.Skills[10] * Rules.Mobility * 3;
                break;
        }
        a.Ready = Tick + Math.Clamp((int)Math.Round(delay), 1, 12);
    }

    int SearchPoint(ArenaPlayer a)
    {
        // Each leg ends once. Crossing the central boundary in the other
        // direction cannot send an explorer back to the same meeting point.
        const int center = 8 * ArenaMap.Width + 12;
        if (a.Waypoint == 0 && ArenaMap.Range(a.Cell, center) <= 2) a.Waypoint++;
        int side = a.Team == 0 ? 18 : 4;
        for (int i = 0; i < 7; i++)
        {
            int goal = a.Waypoint switch
            {
                0 => center,
                1 => 8 * ArenaMap.Width + side,
                2 => 2 * ArenaMap.Width + side,
                3 => 2 * ArenaMap.Width + 22 - side,
                4 => 14 * ArenaMap.Width + 22 - side,
                5 => 14 * ArenaMap.Width + side,
                _ => center
            };
            if (Map.Distance(a.Cell, goal) is not (0 or int.MaxValue)) return goal;
            a.Waypoint = a.Waypoint >= 6 ? 1 : a.Waypoint + 1;
        }
        return a.Cell;
    }

    ArenaAction Navigate(ArenaPlayer a, ArenaPlayer? enemy, ArenaAction action, int shield, ArenaAction stationary)
    {
        int waypoint = SearchPoint(a);
        bool assemble = a.Waypoint == 0 && a.Used == Strategy.目標重視 &&
            a.Objective != ArenaObjective.追跡 && Tick >= a.ReplanUntil;
        bool chase = enemy != null && !assemble;
        int goal = chase ? enemy!.Cell : waypoint;
        int Penalty(int cell) => Players.Count(p => p.Hp > 0 && p.Cell == cell) * 2 + (cell == a.Previous ? 1 : 0);
        int next = action switch
        {
            ArenaAction.遮蔽 => shield,
            ArenaAction.後退 => Map.Neighbors(a.Cell).MaxBy(c => ArenaMap.Range(c, enemy!.Cell)),
            _ => Map.NextStep(a.Cell, goal, Penalty)
        };
        int loop = a.RepeatedRoute(next);
        if (loop > 0)
        {
            int rejected = next;
            // Use the already evaluated actions, including aid and rest, if
            // circling between a shield and a retreat or already in reach.
            if (enemy != null && ArenaMap.Range(a.Cell, enemy.Cell) <= 5)
            {
                a.Redirect(Tick, loop, rejected, null);
                return stationary;
            }
            action = ArenaAction.移動;
            chase = enemy != null;
            goal = enemy?.Cell ?? waypoint;
            next = Map.NextStep(a.Cell, goal, c => Penalty(c) + (c == rejected ? 20 : 0));
            if (next == rejected)
            {
                next = Map.Neighbors(a.Cell).Where(c => c != rejected).OrderBy(c => a.RecentCells.TakeLast(loop).Contains(c))
                    .ThenBy(c => Map.Distance(c, goal)).ThenBy(Penalty).FirstOrDefault(a.Cell);
            }
            a.Redirect(Tick, loop, rejected, next == a.Cell ? null : next);
        }
        if (next == a.Cell) return stationary;
        if (action == ArenaAction.遮蔽)
            a.Decide(Tick, ArenaObjective.遮蔽を取る, "相手を発見し、近くに遮蔽がある", enemy!.Id, next);
        else if (action == ArenaAction.後退)
            a.Decide(Tick, ArenaObjective.距離を取る, "HPが減り、相手が近い", enemy!.Id, next);
        else if (chase)
            a.Decide(Tick, ArenaObjective.追跡, "相手が見えるが、まだタグが届かない", enemy!.Id, goal);
        else if (a.Waypoint == 0)
            a.Decide(Tick, ArenaObjective.中央に集合, "中央の集合地点に向かう", goal: goal);
        else
            a.Decide(Tick, ArenaObjective.相手を探す, "相手が見えないので次の地点を確認する", goal: goal);
        a.Move(Tick, next);
        return action;
    }

    public BattleResult Finish()
    {
        while (!Finished) Step();
        if (result != null) return result;
        var scores = Players.GroupBy(p => p.Team).OrderBy(g => g.Key)
            .Select(g => (g.Count(p => p.Hp > 0), g.Sum(p => p.Hp))).ToArray();
        int comparison = scores[0].CompareTo(scores[1]);
        List<Performance> stats = [];
        foreach (var p in Players)
        {
            int injury = !Request.Match && p.Received > 0 &&
                random.Chance(Catalog.Rules.InjuryChance * (p.Hp == 0 ? 1.7 : .6)) ? random.Pick(new[] { 1, 1, 3, 6 }) : 0;
            double points = Math.Round(p.Damage * .23 + p.Supports * 3 + p.Knockouts * 7 + p.Steps * .12 + (p.Hp > 0 ? 4 : 0), 2);
            stats.Add(new(p.Id, p.Used, p.Obeyed > 0, points, injury, 1 + Math.Min(3, points / 20), p.Damage, p.Received,
                p.Attacks, p.Hits, p.Knockouts, p.Supports, (p.OutTick == 0 ? Tick : p.OutTick) / (double)TicksPerSecond,
                p.Obeyed, p.Declined, p.Hp, p.Steps));
        }
        return result = new(Request, comparison == 0 ? -1 : comparison > 0 ? 0 : 1, stats) { Seconds = Seconds, Assists = assists };
    }
}
