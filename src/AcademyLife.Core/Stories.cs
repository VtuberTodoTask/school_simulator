namespace AcademyLife.Core;

public sealed partial class Simulation
{
    void InitialCandidates()
    {
        var w = World;
        var def = w.Definition;
        var pool = w.Active.OrderByDescending(s => Aptitude(s) + R.Unit() * 48).ToArray();
        foreach (var s in pool.Take(def.CandidateCount)) s.Candidate = "主人公";
        foreach (var s in pool.Skip(def.CandidateCount).Take(def.FriendCount)) s.Candidate = "友人";
        if (Rules.PlayerCandidateBias)
        {
            int roll = R.Index(100);
            w.Player.Candidate = roll < Rules.HeroPercent ? "主人公" :
                roll < Rules.HeroPercent + Rules.FriendPercent ? "友人" : "モブ";
        }
    }

    double Aptitude(Student s)
    {
        var d = World.Definition;
        return s.Skills[d.Skill] * 0.55 + (s.Organization == d.Organization ? 9 : 0) +
            (d.Id == "festival" ? s.Wins * 3 + s.Policy.Training : s.Curiosity / 7.0 + s.Policy.Study) +
            s.Involvement * 5;
    }

    void ProcessStory()
    {
        var w = World;
        var story = w.Story;
        if (story.Stage >= w.Definition.Nodes.Length) return;
        var node = w.Definition.Nodes[story.Stage];
        if (w.Weeks + 1 != node.Week) return;
        bool present;
        if (story.Stage == 0)
        {
            foreach (var s in w.Active)
            {
                bool invited = s.Candidate != "モブ" || s.Organization == w.Definition.Organization || R.Chance(0.12);
                if (!invited) continue;
                s.Knowledge.Add(node.Notice);
                if (s.Id == w.PlayerId) continue;
                TakeOpportunity(s, R.Chance(0.42 + s.Curiosity / 200.0));
            }
            present = w.Player.Knowledge.Contains(node.Notice);
        }
        else if (story.Stage == 1)
        {
            SelectHero();
            SelectFriend();
            SaveRoles();
            present = InCast(w.PlayerId);
        }
        else present = InCast(w.PlayerId);
        if (present)
        {
            w.Pending = new("story", node.Prompt, [node.Yes, node.No]);
            return;
        }
        CompleteNode(null);
    }

    void TakeOpportunity(Student s, bool accept)
    {
        if (accept)
        {
            s.Involvement += 3;
            if (s.Candidate == "モブ") s.Candidate = "友人";
            else if (s.Candidate == "友人" && Aptitude(s) > World.Definition.Threshold) s.Candidate = "主人公";
        }
        else { s.Declined = true; s.Candidate = "モブ"; }
    }

    bool InCast(int id) => World.Story.Hero == id || World.Story.Friend == id;
    void SelectHero()
    {
        var w = World;
        w.Story.Hero = w.Active.Where(s => !s.Declined && s.Involvement > 0)
            .Select(s => (s.Id, Score: Aptitude(s) + (s.Candidate == "主人公" ? 14 : 0) + R.Unit() * 18))
            .Where(x => x.Score >= w.Definition.Threshold).OrderByDescending(x => x.Score)
            .Select(x => (int?)x.Id).FirstOrDefault();
    }

    void SelectFriend()
    {
        var w = World;
        w.Story.Friend = null;
        if (w.Story.Hero is not int hero) return;
        w.Story.Friend = w.Active.Where(s => s.Id != hero && !s.Declined)
            .Select(s =>
            {
                var link = w.FindRelation(hero, s.Id);
                double closeness = (link?.Trust ?? 0) + (link?.Love ?? 0) * 0.5;
                double bonus = (s.Candidate == "友人" ? 11 : 0) + s.Involvement * 2;
                return (s.Id, Eligible: closeness > 0 || s.Involvement > 0,
                    Score: closeness + bonus + (s.Partner == hero ? 18 : 0) + R.Unit() * 8);
            }).Where(x => x.Eligible).OrderByDescending(x => x.Score).Select(x => (int?)x.Id).FirstOrDefault();
    }

    void SaveRoles()
    {
        var s = World.Story;
        var last = s.Roles.LastOrDefault();
        if (last == null || last.Hero != s.Hero || last.Friend != s.Friend)
            s.Roles.Add(new(World.Weeks + (World.Phase == WeekPhase.Start ? 0 : 1), s.Hero, s.Friend));
    }

    void RefreshRoles()
    {
        var w = World;
        var story = w.Story;
        if (story.Stage != 2) return;
        if (story.Hero is int h && w.Students[h].Graduated)
        {
            story.Hero = null;
            if (w.Definition.ReplaceMissing) SelectHero();
            SelectFriend();
        }
        else if (story.Friend is int f && w.Students[f].Graduated) SelectFriend();
        SaveRoles();
    }

    void CompleteNode(bool? playerChoice)
    {
        var w = World;
        var story = w.Story;
        var def = w.Definition;
        var node = def.Nodes[story.Stage];
        if (playerChoice.HasValue) w.Log(node.Prompt + "「" + (playerChoice.Value ? node.Yes : node.No) + "」");
        if (story.Stage == 0 && playerChoice.HasValue) TakeOpportunity(w.Player, playerChoice.Value);
        if (story.Stage == 1)
        {
            foreach (int? id in new[] { story.Hero, story.Friend })
            {
                if (id is not int who) continue;
                var s = w.Students[who];
                s.Knowledge.Add(node.Notice);
                bool accept = who == w.PlayerId ? playerChoice == true : R.Chance(0.84 + s.Ambition / 900.0);
                if (accept) s.Involvement++;
                else { s.Declined = true; s.Candidate = "モブ"; }
            }
            if (story.Hero is int h && w.Students[h].Declined)
            {
                story.Hero = null;
                if (def.ReplaceMissing) SelectHero();
                SelectFriend();
            }
            else if (story.Friend is int f && w.Students[f].Declined) SelectFriend();
            SaveRoles();
        }
        if (story.Stage == 2)
        {
            int outcome = 2;
            if (story.Hero is int hero)
            {
                var lead = w.Students[hero];
                bool cooperate = hero == w.PlayerId ? playerChoice == true : R.Chance(0.4 + lead.Discipline / 220.0);
                double aid = story.Friend == null || (story.Friend == w.PlayerId && playerChoice == false) ? 0 : 0.13;
                bool success = def.Id == "festival" ? R.Chance(0.18 + lead.Skills[12] / 200 +
                    lead.Wins / 45.0 + aid + (cooperate ? 0.08 : 0)) : cooperate && R.Chance(0.55 + aid + lead.Curiosity / 450.0);
                outcome = success ? 0 : 1;
            }
            story.Ending = def.Endings[outcome];
            if (def.Id == "festival" || InCast(w.PlayerId)) w.Log(story.Ending + "。");
        }
        if (def.Id == "festival" || playerChoice.HasValue) w.Log(node.Notice);
        story.History.Add(new(w.Weeks + 1, node.Notice));
        story.Stage++;
    }
}
