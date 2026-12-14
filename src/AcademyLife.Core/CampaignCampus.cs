namespace AcademyLife.Core;

public record SharedMoment(int Period, int From, int To, string Kind);
public record ArenaBonus(int Student, string Source, string Stat, double Amount);

public sealed partial class CampaignState
{
    public List<SharedMoment> Moments { get; init; } = [];
    public int? Buddy { get; set; }
    public int ArenaTick { get; set; }
    public List<ArenaBonus> ArenaBonuses { get; set; } = [];
}

public sealed partial class Campaign
{
    Arena? watching;
    public bool Waiting => State.CurrentStory != null || PendingAction;
    bool PendingAction => State.ChildhoodChoice != null || State.Deciding || World.StagedBattle != null;
    void Admit()
    {
        Snapshot();
        State.Phase = LifePhase.学園育成;
        State.Knowledge.Personality = true;
        World.InitialSkills = [.. Player.Skills];
        foreach (var s in World.Students)
        {
            if (s.Id != Player.Id)
            {
                s.Profile.Shift((s.Discipline - 50) / 3, (s.Sociability - s.Ambition) / 4);
            }
            s.Profile.EntryAlignment = s.Profile.Alignment;
            State.Growth[s.Id].Revealed = true;
            var weights = Coup.Definition.OrgWeights.ToArray();
            weights[1] += Math.Max(0, s.Profile.Order / 5);
            weights[2] += (int)s.Skills[11] / 12;
            weights[4] += (int)s.Skills[0] / 15;
            s.Organization = R.Weighted(weights);
        }
        // The local cast must include someone from each side of the dispute.
        foreach (int organization in new[] { 1, 2 })
        {
            if (World.Students.Any(s => s.Organization == organization)) continue;
            var group = World.Students.Where(s => s.Id != Player.Id)
                .GroupBy(s => s.Organization).MaxBy(g => g.Count())!;
            group.MaxBy(s => s.Skills[organization == 1 ? 7 : 11])!.Organization = organization;
        }
        string welcome = Player.Organization == 0 ? "組織には属さず、寮の仲間と新生活を始めた。" :
            Catalog.Campus.Organizations[Player.Organization] + "の一員として学園生活が始まった。";
        Narrate("school.entry", facts: new() { ["schedule"] = NextMatch()?.ToString() ?? "" });
        State.Knowledge.Organization = true;
        Highlight("入学　" + KnownSchool!.Name, welcome);
        Narrate("school.org", facts: new() { ["detail"] = OrganizationDescription });
        Log(NextMatch()!.ToString());
        Narrate("coup.intro");
    }
    void SchoolLife()
    {
        foreach (var s in World.Students)
        {
            s.Grade = (World.Weeks - 1) / Rules.YearPeriods + 1;
            if (s.Id != Player.Id && R.Chance(.12)) State.Growth[s.Id].Focus = R.Index(5);
            if (s.Id != Player.Id && !R.Chance(.32)) continue;
            var others = World.Students.Where(t => t.Id != s.Id).ToArray();
            int[] weights = others.Select(t => 2 + (t.Organization == s.Organization ? 3 : 0)
                + Math.Min(15, (World.FindRelation(s.Id, t.Id)?.Meetings ?? 0) * 4)).ToArray();
            var peer = others[R.Weighted(weights)];
            bool social = State.Growth[s.Id].Focus == 4;
            bool invited = R.Chance(.23 + peer.Sociability / 400.0);
            bool colleagues = s.Organization != 0 && s.Organization == peer.Organization;
            string kind = invited ? "放課後の誘い" : colleagues ? "所属組織の活動" : "日常の交流";
            double delta = (social ? 3.6 : 1.2) + State.Growth[s.Id].Bonus("trust");
            Share(s, peer, kind, delta);
            if (s.Id == Player.Id)
                Log(invited ? peer.Name + "に誘われ、放課後を一緒に過ごした。" : peer.Name + "と" + kind + "。");
            if (s.Organization == 0) continue;
            s.Service += colleagues && !invited ? 2 : .4;
            int rank = s.Service >= 15 && s.Skills[7] >= 55 ? 2 : s.Service >= 5 ? 1 : 0;
            if (rank <= s.Rank) continue;
            s.Rank = rank;
            if (s.Id == Player.Id) Log(Catalog.Campus.Organizations[s.Organization] + "の" + Catalog.Campus.Ranks[rank] + "になった。");
        }
        if (World.Weeks == 1 || World.Weeks % Rules.MatchInterval == 0)
        {
            ArrangeBattle(true);
            if (World.StagedBattle == null)
                Highlight("模擬戦の予定変更", Player.Recovery > 0 ? "療養のため、今回の合同模擬戦は欠席した。" :
                    "参加できる生徒が足りず、今回の合同模擬戦は中止になった。", "battle.absent");
        }
        if (NextMatch() is { } next && next.Week == World.Weeks + 1) Log("次期の予定　" + next);
    }
    void Share(Student a, Student b, string kind, double trust)
    {
        State.Moments.Add(new(State.Period, a.Id, b.Id, kind));
        void Remember(Student from, Student to)
        {
            var r = World.Link(from.Id, to.Id);
            r.Trust = Math.Clamp(r.Trust + trust * (.8 + from.Sociability / 200.0), 0, 100);
            if (from.RomanticInterest > .65 && r.Trust > 8) r.Love = Math.Min(100, r.Love + trust * .7);
            r.Meetings++;
            r.LastWeek = World.Weeks;
        }
        Remember(a, b);
        Remember(b, a);
    }
    void FindBuddy()
    {
        foreach (var peer in World.Students.Where(s => s.Id != Player.Id).OrderByDescending(s => Bond(s.Id)))
        {
            if (Bond(peer.Id) < 28) break;
            State.Buddy = peer.Id;
            State.Achievements.Add("肩を並べて");
            Highlight("バディ成立", peer.Name + "と、これからも互いを支え合う約束をした。");
            BuddyStory();
            break;
        }
    }
    double Bond(int id)
    {
        var a = World.FindRelation(Player.Id, id);
        var b = World.FindRelation(id, Player.Id);
        if (a == null || b == null || a.Meetings < 3) return 0;
        return Math.Min(a.Trust, b.Trust) + Math.Min(a.Love, b.Love) * .25 + Math.Min(8, a.Meetings) * .8
            + (World.Students[id].Organization == Player.Organization ? 2 : 0)
            + (Math.Abs(World.Students[id].Discipline - Player.Discipline) < 18 ? 1 : 0);
    }
    void ArrangeBattle(bool match)
    {
        if (World.StagedBattle != null) throw new InvalidOperationException("競技の完了を待っています。");
        var peers = World.Students.Where(s => s.Id != Player.Id && s.Recovery == 0).OrderBy(_ => R.Next()).ToList();
        if (peers.Count == 0 || Player.Recovery > 0) return;
        int size = Math.Min(4, (peers.Count + 1) / 2);
        var allies = peers.OrderByDescending(s => s.Id == State.Buddy ? 100 :
            (match ? 0 : State.Stances[s.Id] == State.Stances[Player.Id] ? 10 : -10) + (s.Organization == Player.Organization ? 3 : 0))
            .Take(size - 1).ToList();
        var rivals = peers.Except(allies).OrderByDescending(s => !match && State.Stances[s.Id] != State.Stances[Player.Id]).Take(size).ToList();
        int[][] teams = [[Player.Id, .. allies.Select(s => s.Id)], rivals.Select(s => s.Id).ToArray()];
        World.StagedBattle = new(World.Weeks, match, R.Next(), teams,
            Growth.Focus == 1 ? Strategy.攻撃重視 : Strategy.自律,
            Growth.Focus == 3 ? Strategy.支援重視 : Growth.Focus == 1 ? Strategy.攻撃重視 : Strategy.目標重視, [Player.Id, rivals[0].Id],
            match ? "学内合同模擬戦" : "評議場の防衛戦", match ? PurposeOfClass(World.Weeks) : "委員の一部が評議場の通路を封鎖しようとしています。");
        State.ArenaTick = 0;
        watching = null;
    }
    public Arena CurrentArena()
    {
        if (State.CurrentStory != null) throw new InvalidOperationException("試合開始まで進めてください。");
        if (watching != null) return watching;
        var request = World.StagedBattle ?? throw new InvalidOperationException("競技はありません。");
        var copies = new Dictionary<int, Student>();
        State.ArenaBonuses.Clear();
        foreach (int id in request.Teams.SelectMany(t => t))
        {
            var copy = World.Students[id].ArenaCopy();
            copies[id] = copy;
            void Apply(string source, int stat, double value)
            {
                copy.Skills[stat] += value;
                State.ArenaBonuses.Add(new(id, source, Catalog.Campus.Skills[stat], value));
            }
            foreach (var (source, effect, value) in State.Growth[id].Modifiers())
                if (effect.StartsWith("arena:")) Apply(source, int.Parse(effect[6..]), value);
            if (id == Player.Id && State.Buddy is int buddy && request.Teams[0].Contains(buddy))
                Apply(World.Students[buddy].Name + "の援護", 12, 4 + World.Students[buddy].Skills[12] * .06);
        }
        watching = new(World, request, copies);
        for (int i = 0; i < State.ArenaTick; i++) watching.Step();
        return watching;
    }
    public void StepArena()
    {
        var arena = CurrentArena();
        arena.Step();
        State.ArenaTick = arena.Tick;
        if (arena.Finished) FinishBattle();
    }
    public void FinishBattle()
    {
        var result = CurrentArena().Finish();
        var request = result.Request;
        World.Battles.Add(result);
        World.StagedBattle = null;
        State.ArenaTick = 0;
        watching = null;
        foreach (var p in result.Performances)
        {
            var s = World.Students[p.Student];
            var d = State.Growth[s.Id];
            if (request.Match) d.Matches++; else d.FieldBattles++;
            if (result.Winner >= 0 && request.Teams[result.Winner].Contains(s.Id)) s.Wins++;
            s.Recovery = p.Recovery;
            s.Health = Math.Max(0, s.Health - p.Recovery * 4);
        }
        foreach (int id in request.Teams[0].Skip(1))
            Share(Player, World.Students[id], request.Match ? "模擬戦で共闘" : "評議場で共闘", 1.1);
        foreach (var aid in result.Assists)
            Share(World.Students[aid.From], World.Students[aid.To], "戦闘中の支援", .5);
        var own = result.Performances.First(p => p.Student == Player.Id);
        Log(request.Event + "　" + result.Outcome + $"。{Player.Name}の命中{own.Hits}・支援{own.Supports}・評価{own.Points:0}。");
        if (request.Match && result.Winner == 0) State.Achievements.Add("模擬戦の勝利");
        if (own.Supports > 0) State.Achievements.Add("救いの手");
        foreach (var p in result.Performances) Learn(World.Students[p.Student]);
        if (request.Match) Narrate("battle.after", battle: result);
        CharacterBattle(result);
        if (!request.Match) ApplyFieldResult(result, own);
        else if (State.Deciding) Narrate("coup.decision");
        if (World.Weeks == Rules.SchoolPeriods && !State.Deciding) Graduate();
    }
}
