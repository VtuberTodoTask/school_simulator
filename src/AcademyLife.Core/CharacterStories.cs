namespace AcademyLife.Core;

public sealed partial class Campaign
{
    // The five existing activity preferences supply aspirations, never a promised ending.
    static string PeerGoal(Student peer) => peer.Goal switch
    {
        0 when peer.Curiosity >= 50 => "超常性の個人差を研究する",
        0 => "図書館で古い学園の記録を整理する",
        1 when peer.Ambition >= 50 => "競技選手として大会に出る",
        1 => "初めて競技に出る子のコーチになる",
        2 when peer.Sociability >= 50 => "街に誰でも立ち寄れる食堂を開く",
        2 => "寮で新入生の相談に乗る",
        3 when peer.Organization == 4 => "科学部の研究を街の人に紹介する",
        3 when peer.Organization == 3 => "競技大会の運営を手伝う",
        3 => "学園と街の話し合いに立ち会う",
        _ => "小さな店を開いて、自分で焼いたパンを売る"
    };

    // Keep the original cast even if a different student becomes the closest friend later.
    int? StoryPeer(string id) => State.Stories.FirstOrDefault(s => s.Context.Id == id)?.Context.Peer;

    IEnumerable<int> FamiliarPeers() => World.Relations.Values
        .Where(r => r.From == Player.Id && r.Meetings > 0)
        .OrderByDescending(r => r.To == State.Buddy).ThenByDescending(r => r.Trust)
        .ThenByDescending(r => r.Meetings).ThenBy(r => r.To).Select(r => r.To);

    // Each of these conversations has a single subject per playthrough.
    bool Talk(string id, int? peer, BattleResult? battle = null) =>
        peer is int actor && StoryPeer(id) == null && Narrate(id, actor, battle: battle);

    void CharacterPeriod()
    {
        var contact = State.Moments.LastOrDefault(m => m.Period == State.Period && m.From == Player.Id);
        if (contact == null) return;
        if (World.Weeks == 1)
        {
            Talk("char.meet", contact.To);
            return;
        }

        // Leave gaps for short daily logs, tournaments, announcements and decisions.
        if (World.StagedBattle != null || World.Weeks == Rules.OmenPeriod ||
            World.Story.Stage == 1 && World.Weeks >= State.CrisisAt - 1 ||
            World.Story.Stage == 2 && World.Weeks >= State.NextDecision ||
            State.Stories.Any(s => s.Context.Period >= State.Period - 1 && s.Context.Id.StartsWith("char.", StringComparison.Ordinal)))
            return;

        if (World.Story.Stage == 2)
        {
            var opponents = FamiliarPeers().Where(id => State.Stances[id] * State.Stances[Player.Id] == -1);
            foreach (int id in opponents)
                if (Talk("char.dispute", id)) return;
            return;
        }

        int? guide = StoryPeer("char.meet");
        if (World.Story.Stage == 3)
        {
            if (Talk("char.truce", StoryPeer("char.dispute"))) return;
            if (World.Weeks >= Rules.SchoolPeriods - 1 && Talk("char.map", guide)) return;
            if (World.Weeks >= Rules.YearPeriods * 2 && Talk("char.future", guide)) return;
        }

        // Let the first few periods reflect who actually approached the player. Give a
        // returning classmate a turn before the dispute takes over the school calendar.
        if (World.Weeks >= Rules.OmenPeriod - 1 && Talk("char.best", guide)) return;
        if (contact.Kind == "放課後の誘い" && Talk("char.invite", contact.To)) return;
        if (World.Story.Stage == 0)
        {
            if (contact.Kind == "所属組織の活動" && Talk("char.duty", contact.To)) return;
            if (Talk("char.worry", contact.To)) return;
        }
        if (Talk("char.best", guide)) return;
        if (Talk("char.advice", StoryPeer("char.worry"))) return;
        if (World.Story.Stage == 1 && Talk("char.rumor", contact.To)) return;
        if (Talk("char.mutual", StoryPeer("char.love"))) return;
        foreach (int id in FamiliarPeers())
            if (Talk("char.love", id)) return;

        if (Talk("char.friend", StoryPeer("char.advice"))) return;
        if (guide is int peer && State.Growth[peer].Revealed && Talk("char.gift", peer)) return;
        if (World.Weeks <= Rules.SchoolPeriods - 4)
            foreach (int id in FamiliarPeers())
                if (Talk("char.worry", id)) return;
    }

    void BuddyStory() => Talk("char.buddy", State.Buddy);

    void CharacterCrisis()
    {
        if (World.Story.Stage == 2) Talk("char.crisis", FamiliarPeers().Cast<int?>().FirstOrDefault());
    }

    void CharacterBattle(BattleResult result)
    {
        // Only refer to actual participants and their actions in this particular battle.
        var allies = result.Request.Teams[0].Where(id => id != Player.Id)
            .OrderByDescending(id => id == State.Buddy)
            .ThenByDescending(id => World.FindRelation(Player.Id, id)?.Trust ?? 0).ToArray();
        int? mate = allies.Cast<int?>().FirstOrDefault();
        if (!result.Request.Match)
        {
            if (Player.Recovery > 0 && Talk("char.visit", allies.Where(id => World.Students[id].Recovery == 0)
                    .Cast<int?>().FirstOrDefault(), result)) return;
            Talk("char.field", mate, result);
            return;
        }
        if (result.Winner == 1 && Talk("char.comfort", mate, result)) return;
        if (State.Buddy is int buddy && allies.Contains(buddy) && Talk("char.signal", buddy, result)) return;
        var aid = result.Assists.FirstOrDefault(a => a.To == Player.Id && a.Amount > 0 && allies.Contains(a.From));
        if (Talk("char.aid", aid?.From, result)) return;
        if (Talk("char.match", mate, result)) return;
        var rivals = result.Request.Teams[1];
        if (StoryPeer("char.rival") is int rival && rivals.Contains(rival) && Talk("char.rematch", rival, result)) return;
        if (Talk("char.rival", rivals.OrderByDescending(id => World.Students[id].Ambition)
                .Cast<int?>().FirstOrDefault(), result)) return;
        if (StoryPeer("char.match") is int partner && allies.Contains(partner)) Talk("char.replay", partner, result);
    }
}
