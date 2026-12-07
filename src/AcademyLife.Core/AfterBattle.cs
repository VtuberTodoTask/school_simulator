namespace AcademyLife.Core;

public sealed partial class Simulation
{
    void AfterBattleLife()
    {
        var w = World;
        int me = w.PlayerId;
        var battle = w.Battles.LastOrDefault(b => b.Seconds > 0 && b.Request.Week < Now && Now - b.Request.Week <= 4 &&
            b.Request.Teams.Any(t => t.Contains(me)));
        if (battle == null) return;
        int side = Array.FindIndex(battle.Request.Teams, t => t.Contains(me));
        var mates = battle.Request.Teams[side].Where(id => id != me).ToArray();
        var opponents = battle.Request.Teams[1 - side];
        var own = battle.Performances.Single(p => p.Student == me);
        List<(LifeEvent Event, Student Peer)> candidates = [];
        void Add(string id, IEnumerable<int> ids)
        {
            var def = EventLibrary.All[id];
            if (!Available(def, Now) || Diary.Entries.Any(e => e.Id == id && e.BattleWeek == battle.Request.Week)) return;
            foreach (int k in ids.Distinct())
                if (k != me && !w.Students[k].Graduated) candidates.Add((def, w.Students[k]));
        }
        var others = battle.Performances.Where(p => p.Student != me).ToArray();
        Add("bt-invite", others.Select(p => p.Student).Where(id => w.Students[id].Organization != 0 &&
            w.Students[id].Organization != w.Player.Organization && w.Students[id].School == w.Player.School &&
            own.Points >= 28 && own.Points + OrganizationFit(w.Player,w.Students[id].Organization) >= 30));
        Add("bt-aid", battle.Assists.Where(a => a.To == me).Select(a => a.From));
        Add("bt-meet", opponents);
        Add("bt-admire", others.Where(p => p.Points >= 35 && p.Points > own.Points).Select(p => p.Student));
        if (battle.Winner == 1 - side) Add("bt-rival", opponents);
        Add("bt-repeat", mates.Where(id => w.Battles.Any(b => b.Request.Week < battle.Request.Week &&
            b.Request.Teams.Any(t => t.Contains(id) && t.Contains(me)))));
        Add("bt-visit", others.Where(p => p.Recovery > 0 && w.Students[p.Student].Recovery > 0).Select(p => p.Student));
        if (battle.Request.Match && own.Points >= 35 && own.Points >= others.Max(p => p.Points))
            Add("bt-nominate", others.Select(p => p.Student));
        if (candidates.Count == 0 || !Diary.Random.Chance(.47)) return;
        var selected = Diary.Random.Pick(candidates);
        OfferLifeEvent(selected.Event, selected.Peer);
        Diary.Entries[^1].BattleWeek = battle.Request.Week;
    }
}
