using System.Globalization;
using System.Text.Json.Serialization;

namespace AcademyLife.Core;

public sealed partial class CampaignState
{
    // Completed history and the presentation queue share an append-only sequence.
    public List<StoryEvent> Stories { get; init; } = [];
    public int StoryIndex { get; set; }
    public int SceneIndex { get; set; }
    public int PageIndex { get; set; }
    public HashSet<string> ReadKeys { get; init; } = [];
    [JsonIgnore] public StoryEvent? CurrentStory => Stories.ElementAtOrDefault(StoryIndex);
}

public sealed partial class Campaign
{
    public IEventTextProvider TextProvider { get; init; } = new FixedEventTextProvider(StoryBook.Default);

    public void NextLine(bool read)
    {
        if (State.CurrentStory is not { } story) return;
        if (read) State.ReadKeys.Add(story.Scenes[State.SceneIndex].ReadKey);
        State.PageIndex = 0;
        if (++State.SceneIndex >= story.Scenes.Length) SkipEvent();
    }
    public void SkipEvent()
    {
        if (State.CurrentStory == null) return;
        State.StoryIndex++;
        State.SceneIndex = State.PageIndex = 0;
    }
    public void SkipSeen()
    {
        var story = State.CurrentStory;
        while (story != null && story == State.CurrentStory && State.ReadKeys.Contains(story.Scenes[State.SceneIndex].ReadKey))
            NextLine(false);
    }

    static string Number(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    static string Flag(bool value) => value ? "true" : "false";
    static string Org(Student s) => Catalog.Campus.Organizations[s.Organization];
    static string Best(Student s) => Catalog.Campus.Skills[Array.IndexOf(s.Skills, s.Skills.Max())];
    StoryActor Actor(Student s)
    {
        bool known = s != Player || State.Knowledge.Personality;
        return new(s.Id, s.Name, s == Player ? OrganizationName : Org(s),
            known ? Catalog.Campus.Appearances[s.Appearance] : "",
            known ? new(s.Curiosity, s.Discipline, s.Sociability, s.Ambition) : null,
            known ? s.Profile.Alignment : Unknown);
    }

    Dictionary<string, StoryActor> Cast(StoryDefinition d, int? peer)
    {
        var cast = new Dictionary<string, StoryActor> { ["player"] = Actor(Player) };
        int Member(int org) => World.Students.FirstOrDefault(s => s.Organization == org && s.Id != Player.Id)?.Id ?? Player.Id;
        int Close() => State.Stories.FirstOrDefault(e => e.Context.Cast.ContainsKey("close"))?.Context.Cast["close"].Id
            ?? World.Students.Where(s => s.Id != Player.Id).MaxBy(s => World.FindRelation(Player.Id, s.Id)?.Trust ?? 0)!.Id;
        foreach (string role in d.Roles)
        {
            int? id = role switch
            {
                "peer" => peer, "buddy" => State.Buddy, "close" => Close(),
                "hero" when State.Encountered => World.Story.Hero, "friend" when State.Encountered => World.Story.Friend,
                "discipline" => Member(2), "council" => Member(1), _ => null
            };
            if (id.HasValue) cast[role] = Actor(World.Students[id.Value]);
        }
        return cast;
    }
    StoryOption[] Options(StoryDefinition d)
    {
        if (d.Id == "childhood.choice")
            return Catalog.Childhood[State.ChildhoodChoice!].Options.Select((o, i) =>
                new StoryOption(i.ToString(), o.Label, "", "", true)).ToArray();
        if (d.Id != "coup.decision") return [];
        return Incident.Routes.Select(r =>
            new StoryOption(r.Id, RouteName(r), Restriction(r), RouteHint(r), Available(r))).ToArray();
    }
    string Career() => State.PersonalEnding switch
    {
        "" => "",
        var s when s.EndsWith("と人生を共にする") => "love",
        var s when s.EndsWith("と地域の相談所を開く") => "buddy",
        "学園で研究者への道を歩む" => "research",
        "競技・防衛班の教官になる" => "defense",
        "救護班を率いて後輩を育てる" => "aid",
        "競技選手として舞台に立つ" => "athlete",
        "学園を離れ、平穏な暮らしを築く" => "peace",
        _ => "service"
    };
    StoryContext Capture(StoryDefinition d, int? peer, Dictionary<string, string>? facts, BattleResult? battle)
    {
        var cast = Cast(d, peer);
        var ids = cast.Values.Select(a => a.Id).ToHashSet();
        var bonds = World.Relations.Values.Where(r => r.From == Player.Id && ids.Contains(r.To)
            || r.To == Player.Id && ids.Contains(r.From))
            .Select(r => new StoryBond(r.From, r.To, r.Trust, r.Love, r.Hostility, r.Dislike, r.Meetings)).ToArray();
        var v = new Dictionary<string, string>
        {
            ["school"] = KnownSchool?.Name ?? Unknown, ["org"] = OrganizationName,
            ["focus"] = Rules.Focuses[Growth.Focus].Name,
            ["period"] = Number(State.Period), ["stage"] = Number(World.Story.Stage),
            ["role"] = State.Encountered ? Role : "未定", ["alignment"] = cast["player"].Alignment,
            ["hasBuddy"] = Flag(State.Buddy.HasValue), ["stance"] = Stance(Player.Id),
            ["encountered"] = Flag(State.Encountered), ["gift"] = Growth.Revealed ? Growth.Gift.Name : "未発覚",
            ["giftId"] = Growth.Revealed ? Growth.GiftId : "", ["rank"] = Growth.Revealed ? Curriculum.Ranks[Growth.Rank] : "",
            ["bestStat"] = Unknown,
            ["skills"] = Growth.Arts.Count == 0 ? "なし" :
                string.Join("、", Growth.Arts.Select(p => Curriculum.ByArt[p.Key].Name + Curriculum.Ranks[p.Value])),
            ["matches"] = Number(Growth.Matches), ["fields"] = Number(Growth.FieldBattles), ["wins"] = Number(Player.Wins),
            ["involvement"] = Number(Player.Involvement)
        };
        if (d.Id == "birth")
        {
            v["gender"] = Player.Gender;
            v["origin"] = Background.Origin;
            v["birth"] = Background.Birth ?? "特記事項なし";
        }
        if (KnownSchool is { } academy)
        {
            v["culture"] = academy.Culture;
            v["schoolId"] = Player.School.ToString();
        }
        if (State.Knowledge.Fields.Count == Rules.Focuses.Length)
        {
            v["bestStat"] = Best(Player);
            v["bestValue"] = Number(Math.Round(Player.Skills.Max(), 1));
        }
        foreach (var (id, rank) in Growth.Arts) v["skill:" + id] = Number(rank);
        if (peer is int n)
        {
            var person = World.Students[n];
            var from = World.FindRelation(Player.Id, n);
            var to = World.FindRelation(n, Player.Id);
            v["trust"] = Number(from?.Trust ?? 0); v["love"] = Number(from?.Love ?? 0);
            v["hostility"] = Number(from?.Hostility ?? 0); v["dislike"] = Number(from?.Dislike ?? 0);
            v["reverseTrust"] = Number(to?.Trust ?? 0); v["reverseLove"] = Number(to?.Love ?? 0);
            v["meetings"] = Number(from?.Meetings ?? 0);
            v["peerCuriosity"] = Number(person.Curiosity); v["peerDiscipline"] = Number(person.Discipline);
            v["peerAmbition"] = Number(person.Ambition); v["peerSociability"] = Number(person.Sociability);
            v["peerStance"] = Stance(n); v["peerOrg"] = Org(person);
            if (d.Id == "char.future") v["peerGoal"] = PeerGoal(person);
            if (d.Id == "char.best") v["peerBest"] = Best(person);
            if (d.Id == "char.gift" || State.Stories.Any(s => s.Context.Id == "char.gift" && s.Context.Peer == n))
                v["peerGift"] = State.Growth[n].Gift.Name;
            v["past"] = State.Stories.LastOrDefault(e => e.Context.Peer == n && (d.Requires == null || e.Context.Id == d.Requires))?.Summary ?? "";
        }
        if (cast.TryGetValue("close", out var close))
        {
            v["closeStance"] = Stance(close.Id);
            v["sameCloseBuddy"] = Flag(close.Id == State.Buddy);
        }
        if (State.Buddy is int buddy) v["buddyStance"] = Stance(buddy);
        if (World.Story.Stage > 0)
        {
            v["briefing"] = Incident.Briefings[Player.Organization];
            v["round"] = Number(State.Rounds + (d.Id == "coup.decision" ? 1 : 0));
            v["hasPrevious"] = Flag(State.LastConsequence.Length > 0);
            v["previous"] = State.LastConsequence;
            v["route"] = State.Interventions.LastOrDefault()?.Route ?? "";
            if (d.Id == "coup.decision") v["problem"] = Incident.Dilemmas[Math.Min(State.Rounds, Incident.Dilemmas.Length - 1)];
            if (World.Story.Stage == 3) { v["ending"] = World.Story.Ending; v["aftermath"] = IncidentPrompt; }
            if (State.Phase == LifePhase.エピローグ) { v["personal"] = State.PersonalEnding; v["career"] = Career(); }
        }
        if (battle != null)
        {
            var own = battle.Performances.First(p => p.Student == Player.Id);
            v["outcome"] = battle.Winner switch { 0 => "勝利", 1 => "敗北", _ => "引き分け" };
            v["hits"] = Number(own.Hits); v["supports"] = Number(own.Supports); v["recovery"] = Number(own.Recovery);
        }
        if (facts != null) foreach (var (key, value) in facts) v[key] = value;
        var related = State.Stories.Where(e => peer == null || e.Context.Peer == peer)
            .Select(e => e.Context.Id).Distinct().ToArray();
        return new(d.Id, State.Phase, State.Period, peer, cast, v, Options(d), bonds, related)
        {
            Notes = PublicNotes(d.Id, cast)
        };
    }

    bool Narrate(string id, int? peer = null, Dictionary<string, string>? facts = null, BattleResult? battle = null, StoryMatch? match = null)
    {
        var d = StoryBook.Default[id];
        var previous = State.Stories.Where(e => e.Context.Id == id && e.Context.Peer == peer);
        if (previous.Count() >= d.MaxCount || previous.Any(e => State.Period - e.Context.Period < d.Cooldown)) return false;
        if (d.Requires != null && !State.Stories.Any(e => e.Context.Id == d.Requires && e.Context.Peer == peer)) return false;
        var c = Capture(d, peer, facts, battle) with { Match = match };
        if (!StoryBook.Matches(c, d.When)) return false;
        // A provider receives its own collections, never the live world or the recorded answers.
        var lines = TextProvider.Render(c with
        {
            Cast = new(c.Cast), Values = new(c.Values), Choices = [.. c.Choices], Bonds = [.. c.Bonds],
            Related = [.. c.Related], Notes = [.. c.Notes],
            Match = match == null ? null : match with { Allies = [.. match.Allies], Rivals = [.. match.Rivals] }
        });
        if (d.Format == StoryFormat.Log)
        {
            foreach (var line in lines) Log(line.Text);
            return true;
        }
        State.Stories.Add(new(StoryBook.Expand(c, d.Title), StoryBook.Expand(c, d.Summary), d.Category,
            d.Importance, StoryBook.Expand(c, d.Background), c, [.. lines], d.Format));
        return true;
    }
    void RememberAnswer(string id, string answer, string result)
    {
        int index = State.Stories.FindLastIndex(s => s.Context.Id == id);
        if (index < 0) return; // A game imported during a v0.7 battle has no original question.
        var story = State.Stories[index];
        State.Stories[index] = story with { Context = story.Context with { Answer = answer, Result = result } };
    }
    void ChildhoodStory()
    {
        var scene = Catalog.Childhood[State.ChildhoodChoice!];
        Narrate("childhood.choice", facts: new() { ["sceneTitle"] = scene.Title, ["detail"] = scene.Body, ["memory"] = scene.Id });
    }
    void BeforeMatch()
    {
        if (World.StagedBattle is { Match: true } request && request.Teams[0].Length > 1)
            Narrate("battle.before", request.Teams[0][1]);
        if (World.StagedBattle is { Match: true }) PreviewBattle();
    }
    void AfterStory()
    {
        if (World.Story.Stage == 3 && !State.Stories.Any(e => e.Context.Id == "coup.after")) Narrate("coup.after");
    }
}

