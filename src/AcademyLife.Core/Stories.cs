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
            s.Involvement * 5 + s.Talent[d.Skill]*2 + s.Profile.Affinity(d.Id=="festival" ? 1 : 0);
    }

    void ProcessStory()
    {
        var w = World;
        var story = w.Story;
        if (story.Stage >= w.Definition.Nodes.Length) return;
        var node = w.Definition.Nodes[story.Stage];
        if (w.Weeks + 1 != node.Week) return;
        bool present;
        if (node.Kind is not ("invite" or "select" or "finale"))
        {
            bool visible = node.Kind == "news" || node.Kind == "witness" && w.Player.Involvement > 0 ||
                node.Kind == "cast" && InCast(w.PlayerId) ||
                node.Kind == "ending" && (w.Definition.Id == "festival" || InCast(w.PlayerId));
            if (visible)
            {
                var definition = EventLibrary.All[node.Scene];
                if (definition.Options is { Length: > 0 }) OfferLifeEvent(definition, StoryActor(definition));
                else
                {
                    var scene = StoryScene(node);
                    if (node.Kind == "ending") scene.Result = story.Ending + "。" + scene.Result;
                }
            }
            story.History.Add(new(Now, node.Notice));
            story.Stage++;
            return;
        }
        if (node.Kind == "invite")
        {
            foreach (var s in w.Active)
            {
                bool invited = s.Candidate != "モブ" || s.Organization == w.Definition.Organization || R.Chance(0.12);
                if (!invited) continue;
                s.Knowledge.Add(node.Notice);
                if (s.Id == w.PlayerId) continue;
                TakeOpportunity(s, R.Chance(0.42 + s.Curiosity / 200.0 + (s.Profile.Good-s.Profile.Order*.3)/480));
            }
            present = w.Player.Knowledge.Contains(node.Notice);
        }
        else if (node.Kind == "select")
        {
            SelectHero();
            SelectFriend();
            SaveRoles();
            present = InCast(w.PlayerId);
        }
        else present = InCast(w.PlayerId);
        if (present)
        {
            var scene = StoryScene(node);
            scene.Result = "";
            Diary.Awaiting = Diary.Entries.Count - 1;
            var def = EventLibrary.All[node.Scene];
            string[] options = w.Story.Friend == w.PlayerId && def.CompanionOptions != null ? def.CompanionOptions : [node.Yes, node.No];
            AwaitChoice("story", scene.Body, options);
            return;
        }
        CompleteNode(null);
    }

    Student? StoryActor(LifeEvent e)
    {
        Student? peer = null;
        if (e.Cast == "returning")
        {
            if (e.Requires != null && Diary.LastIndex.ContainsKey(e.Requires)) peer = Actor(e);
            peer ??= Actor(e with { Cast = "classmate" });
        }
        else if (e.Cast == "classmate") peer = Actor(e);
        if (e.Cast == "castmate" && InCast(World.PlayerId))
        {
            var id = World.Story.Hero == World.PlayerId ? World.Story.Friend : World.Story.Hero;
            if (id is int k && !World.Students[k].Graduated) peer = World.Students[k];
        }
        return peer;
    }

    Experience StoryScene(EventNode node)
    {
        var w = World;
        var e = EventLibrary.All[node.Scene];
        var peer = StoryActor(e);
        if (w.Story.Friend == w.PlayerId && peer != null && e.Companion is { } text)
            e = e with { Body = text.Body, Dialogue = text.Dialogue, Result = text.Result };
        var roles = w.Story.Roles;
        if (e.Succession != null && roles.Count > 1 && roles[^1].Week == 104 &&
            roles[^2].Hero is int oldId && roles[^1].Hero is int newId && oldId != newId)
            e = e with { Result = e.Result + e.Succession.Replace("{former}", w.Students[oldId].Name)
                .Replace("{successor}", w.Students[newId].Name) };
        return RecordScene(e, Now, peer);
    }

    void TakeOpportunity(Student s, bool accept)
    {
        if(accept) s.Profile.Shift(0,1);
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
        if (story.Ending.Length > 0 || story.Roles.Count == 0) return;
        if (story.Hero is int h && w.Students[h].Graduated)
        {
            story.Hero = null;
            if (w.Definition.ReplaceMissing) SelectHero();
            SelectFriend();
        }
        else if (story.Friend is int f && w.Students[f].Graduated) SelectFriend();
        SaveRoles();
    }

    void CompleteNode(bool? playerChoice, string? label = null)
    {
        var w = World;
        var story = w.Story;
        var def = w.Definition;
        var node = def.Nodes[story.Stage];
        if (playerChoice.HasValue) w.Log(node.Prompt + "「" + label + "」");
        if (node.Kind == "invite" && playerChoice.HasValue) TakeOpportunity(w.Player, playerChoice.Value);
        if (node.Kind == "select")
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
        if (node.Kind == "finale")
        {
            int outcome = 2;
            if (story.Hero is int hero)
            {
                var lead = w.Students[hero];
                bool cooperate = hero == w.PlayerId ? playerChoice == true : R.Chance(0.4 + lead.Discipline / 220.0 + lead.Profile.Good/450.0);
                double aid = story.Friend == null || (story.Friend == w.PlayerId && playerChoice == false) ? 0 : 0.13;
                bool success = def.Id == "festival" ? R.Chance(0.18 + lead.Skills[12] / 200 +
                    lead.Wins / 45.0 + aid + (cooperate ? 0.08 : 0)) : cooperate && R.Chance(0.55 + aid + lead.Curiosity / 450.0);
                outcome = success ? 0 : 1;
            }
            story.Ending = def.Endings[outcome];
            if (def.Id == "festival" || InCast(w.PlayerId)) w.Log(story.Ending + "。");
        }
        if (def.Id == "festival" || playerChoice.HasValue) w.Log(node.Notice);
        if (playerChoice.HasValue && Diary.Awaiting is int index)
        {
            var scene = Diary.Entries[index];
            scene.Answer = label!;
            scene.Result = node.Kind == "finale" ? story.Ending + "。" : $"手帳に「{scene.Answer}」と書き留めた。";
            Diary.Awaiting = null;
        }
        else if (def.Id == "festival" && !playerChoice.HasValue)
        {
            var e = EventLibrary.All[node.Scene];
            RecordScene(e with { Body = node.Notice, Dialogue = "校内放送「詳しくは本館の掲示をご覧ください」",
                Result = node.Kind == "finale" ? story.Ending + "。" : "学内放送で知らせを聞いた。" }, Now, null);
        }
        story.History.Add(new(w.Weeks + 1, node.Notice));
        story.Stage++;
    }
}
