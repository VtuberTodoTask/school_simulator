using System.Text.Json;
using System.Text.Json.Serialization;

namespace AcademyLife.Core;

public sealed record SkillThreshold(string Skill, double Minimum);
public sealed record EventCondition(int Week = 0, int SeasonWeek = 0, int MinYear = 1, int MaxYear = 3,
    string? Flag = null, string? WithoutFlag = null, bool Member = false, bool Dating = false,
    int FromWeek = 0, int ThroughWeek = 156, int MinFocus = 0, int Delay = 1,
    string? Origin = null, string? Birth = null, string? Trait = null, int MinGood = -100, int MinOrder = -100,
    SkillThreshold? AlternativeToFocus = null)
{
    public bool MeetsFocus(Student student, int activity)
    {
        if (MinFocus == 0 || activity >= 0 && student.Policy.Values()[activity] >= MinFocus) return true;
        if (AlternativeToFocus == null) return false;
        int index = Array.IndexOf(Catalog.Campus.Skills, AlternativeToFocus.Skill);
        return index >= 0 && student.Skills[index] >= AlternativeToFocus.Minimum;
    }
}
public sealed record SceneText(string Body, string Dialogue, string Result);
public sealed record EventEffect(int Skill = -1, double Growth = 0, double Trust = 0, double Happiness = 0,
    string? Flag = null, int Involvement = 0, double Hostility = 0, int Order = 0, int Good = 0);
public sealed record EventOption(string Label, string Result, EventEffect? Effect = null, string Trait = "curiosity");
public sealed record LifeEvent(string Id, string Category, string Title, string Body, string Dialogue, string Result,
    string Source = "life", string Cast = "classmate", int Importance = 1, double Chance = 1,
    int Cooldown = 0, int MaxCount = 1, int Focus = -1, EventCondition? When = null, string? Requires = null,
    string[]? Follows = null, EventEffect? Effect = null, EventOption[]? Options = null, string Decider = "player",
    Dictionary<int, SceneText>? Years = null, SceneText? Companion = null, string[]? CompanionOptions = null,
    string? Succession = null);

public sealed class Experience
{
    public required string Id { get; init; }
    public required string Category { get; init; }
    public required string Title { get; init; }
    public required string Body { get; init; }
    public required string Dialogue { get; init; }
    public int Week { get; init; }
    public int Importance { get; set; }
    public int? Peer { get; init; }
    public int? BattleWeek { get; set; }
    public string Cast { get; init; } = "";
    public string Past { get; init; } = "";
    public string Answer { get; set; } = "";
    public string Result { get; set; } = "";
    public List<StatChange> Changes { get; set; } = [];
    [JsonIgnore] public bool Dedicated => Importance >= 2;
    public string Date => Week == 0 ? "入学の日" : $"{(Week - 1) / 52 + 1}年目 第{(Week - 1) % 52 + 1}週";
}

public sealed class Diary
{
    public int DedicatedScreens { get; set; }
    public int LastOpenedEntry { get; set; } = -1;
    public int LastOpenedChoice { get; set; } = -1;
    public RandomStream Random { get; set; } = new();
    public List<Experience> Entries { get; set; } = [];
    public HashSet<string> Flags { get; set; } = [];
    public Dictionary<string, int> Counts { get; set; } = [];
    public Dictionary<string, int> LastIndex { get; set; } = [];
    public int ReadCount { get; set; }
    public int? Awaiting { get; set; }
    [JsonIgnore] public Experience? Unread => ReadCount < Entries.Count ? Entries[ReadCount] : null;
    public void MarkRead()
    {
        if (Unread == null || ReadCount == Awaiting) return;
        ReadCount++;
    }
    public void OpenForwardEntry()
    {
        if (ReadCount == LastOpenedEntry || Unread?.Dedicated != true) return;
        DedicatedScreens++;
        LastOpenedEntry = ReadCount;
    }
    public void OpenSeparateChoice(int choiceNumber)
    {
        if (LastOpenedChoice == choiceNumber) return;
        DedicatedScreens++;
        LastOpenedChoice = choiceNumber;
    }
    public void OmitReadings(bool skipAll)
    {
        while (Unread is { } entry && ReadCount != Awaiting && (skipAll || entry.Importance < 2)) MarkRead();
    }
}

public static class EventLibrary
{
    public static readonly IReadOnlyDictionary<string, LifeEvent> All = Load();
    static Dictionary<string, LifeEvent> Load()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "data", "events");
        var events = Directory.GetFiles(directory, "*.json").Order(StringComparer.Ordinal)
            .SelectMany(path => JsonSerializer.Deserialize<LifeEvent[]>(File.ReadAllText(path), Catalog.Json)!)
            .ToDictionary(e => e.Id);
        foreach (var e in events.Values)
        {
            if (e.Chance is < 0 or > 1 || e.MaxCount <= 0 || e.Focus is < -1 or > 4 || e.Importance is < 0 or > 3 ||
                (e.Requires != null && !events.ContainsKey(e.Requires)) ||
                (e.Follows ?? []).Any(id => !events.TryGetValue(id, out var child) || child.Requires != e.Id) ||
                (e.Source == "fact" && (e.Effect != null || e.Options != null)) ||
                (e.Options is { Length: > 0 } && e.Importance < 2 && e.Decider == "player"))
                throw new InvalidDataException($"イベント定義が不正です。 {e.Id}");
        }
        return events;
    }
}

public sealed partial class Simulation
{
    Diary Diary => World.Diary;
    int Now => World.Weeks + 1;

    bool Available(LifeEvent e, int week)
    {
        var d = Diary;
        var c = e.When;
        var profile=World.Player.Profile;
        return d.Counts.GetValueOrDefault(e.Id) < e.MaxCount &&
            (!d.LastIndex.TryGetValue(e.Id, out int i) || week - d.Entries[i].Week > e.Cooldown ||
                e.Source == "fact" && e.Cooldown == 0) &&
            (e.Requires == null || d.LastIndex.TryGetValue(e.Requires, out int prev) &&
                week - d.Entries[prev].Week >= (c?.Delay ?? 1)) &&
            (c == null || (c.Week == 0 || c.Week == week) && (c.SeasonWeek == 0 || c.SeasonWeek == World.Week) &&
                week >= c.FromWeek && week <= c.ThroughWeek && c.MeetsFocus(World.Player, e.Focus) &&
                World.Year >= c.MinYear && World.Year <= c.MaxYear && (!c.Member || World.Player.Organization != 0) &&
                (c.Origin==null || profile.OriginId==c.Origin) && (c.Birth==null || profile.BirthId==c.Birth) &&
                (c.Trait==null || profile.Traits.Contains(c.Trait)) && profile.Good>=c.MinGood && profile.Order>=c.MinOrder &&
                (!c.Dating || World.Player.Partner != null) && (c.Flag == null || d.Flags.Contains(c.Flag)) &&
                (c.WithoutFlag == null || !d.Flags.Contains(c.WithoutFlag)));
    }

    Student? Actor(LifeEvent e)
    {
        var w = World;
        var p = w.Player;
        if (e.Cast == "none") return null;
        if (e.Cast == "partner") return p.Partner is int id && !w.Students[id].Graduated ? w.Students[id] : null;
        if (e.Cast == "returning" && e.Requires != null)
        {
            int? id = Diary.Entries[Diary.LastIndex[e.Requires]].Peer;
            return id is int k && !w.Students[k].Graduated && (e.When?.Dating != true || p.Partner == k) &&
                (e.When?.Member != true || w.Students[k].Organization == p.Organization) ? w.Students[k] : null;
        }
        var peers = w.Active.Where(s => s.Id != p.Id && s.School == p.School);
        peers = e.Cast switch
        {
            "colleague" => peers.Where(s => p.Organization != 0 && s.Organization == p.Organization),
            "known" => peers.Where(s => w.FindRelation(p.Id, s.Id)?.Meetings > 0),
            "classmate" => peers.Where(s => s.Grade == p.Grade),
            _ => throw new InvalidDataException(e.Cast)
        };
        var pool = peers.ToArray();
        return pool.Length == 0 ? null : Diary.Random.Pick(pool);
    }

    Experience RecordScene(LifeEvent e, int week, Student? peer)
    {
        var w = World;
        var p = w.Player;
        string Render(string s) => RenderScene(s, peer);
        var earlier = peer == null ? null : e.Cast == "returning" && e.Requires != null &&
            Diary.LastIndex.TryGetValue(e.Requires, out int idx) && Diary.Entries[idx].Peer == peer.Id ?
            Diary.Entries[idx] : Diary.Entries.LastOrDefault(x => x.Peer == peer.Id);
        var link = peer == null ? null : w.FindRelation(p.Id, peer.Id);
        string past = earlier != null ? $"{earlier.Date}の「{earlier.Title}」にも登場。" :
            peer == null ? "" : link?.Meetings > 1 ? $"これまでに{link.Meetings}回、言葉を交わしている。" : "手帳に登場するのは今回が初めて。";
        var text = e.Years?.GetValueOrDefault(w.Year);
        string dialogue = Render(text?.Dialogue ?? e.Dialogue);
        string cast = peer == null ? p.Name : $"{p.Name}、{peer.Name}（{peer.Grade}年・{Campus.Academies[peer.School].Name}）";
        int quote = dialogue.IndexOf('「');
        if (quote > 0 && dialogue[..quote] != peer?.Name && dialogue[..quote] != p.Name)
            cast += "、" + dialogue[..quote];
        if (peer != null && p.Partner == peer.Id) past += " 現在の交際相手。";
        var scene = new Experience { Id = e.Id, Category = e.Category, Title = Render(e.Title), Week = week,
            Body = Render(text?.Body ?? e.Body), Dialogue = dialogue, Importance = e.Importance, Peer = peer?.Id, Cast = cast,
            Past = past, Result = Render(text?.Result ?? e.Result) };
        Diary.LastIndex[e.Id] = Diary.Entries.Count;
        Diary.Counts[e.Id] = Diary.Counts.GetValueOrDefault(e.Id) + 1;
        Diary.Entries.Add(scene);
        if (peer != null && e.Source != "fact" && (link == null || link.LastWeek != week))
        {
            foreach (var (from, to) in new[] { (p, peer), (peer, p) })
            {
                var encounter = w.Link(from.Id, to.Id);
                encounter.Meetings++;
                encounter.LastWeek = week;
                from.Contacts++;
            }
        }
        return scene;
    }

    string RenderScene(string s, Student? peer) => s.Replace("{school}", Campus.Academies[World.Player.School].Name)
        .Replace("{org}", Campus.Organizations[World.Player.Organization]).Replace("{rank}", Campus.Ranks[World.Player.Rank])
        .Replace("{recovery}", World.Player.Recovery.ToString()).Replace("{peer}", peer?.Name ?? "")
        .Replace("{player}", World.Player.Name);

    // An observation records a transaction already committed by campus or battle rules.
    void Observe(string id, Student? peer = null, int? week = null, string? detail = null, List<StatChange>? changes = null)
    {
        var e = EventLibrary.All[id];
        int date = week ?? Now;
        if (!Available(e, date)) return;
        var scene = RecordScene(e, date, peer);
        if (changes != null) scene.Changes.AddRange(changes);
        if (detail != null) scene.Result += detail;
    }

    void ApplyEffect(EventEffect? effect, Student? peer)
    {
        if (effect == null) return;
        var p = World.Player;
        if (effect.Skill >= 0) Grow(p, effect.Skill, effect.Growth);
        if (effect.Trust != 0 && peer != null)
        {
            var link = World.Link(p.Id, peer.Id);
            link.Trust = Bound(link.Trust + effect.Trust);
        }
        p.Happiness = Bound(p.Happiness + effect.Happiness);
        if (peer != null && effect.Hostility != 0)
        {
            var link = World.Link(p.Id,peer.Id);
            link.Hostility = Bound(link.Hostility + effect.Hostility);
        }
        p.Involvement += effect.Involvement;
        p.Profile.Shift(effect.Order,effect.Good);
        if (effect.Flag != null) Diary.Flags.Add(effect.Flag);
    }

    void OfferLifeEvent(LifeEvent e, Student? peer)
    {
        var scene = RecordScene(e, Now, peer);
        var before = e.Effect == null ? null : PublicSnapshot.Capture(World, peer?.Id);
        ApplyEffect(e.Effect, peer);
        scene.Changes.AddRange(Measure(before, e.Title, peer?.Id));
        if (e.Options is not { Length: > 0 } options) return;
        if (e.Decider == "peer" && peer != null)
        {
            int weight(EventOption o) => 10 + (o.Trait switch
            { "discipline" => peer.Discipline, "social" => peer.Sociability, "ambition" => peer.Ambition, _ => peer.Curiosity });
            ResolveOption(scene, options[Diary.Random.Weighted(options.Select(weight).ToArray())]);
            scene.Answer = $"{peer.Name}が「{scene.Answer}」を選んだ。";
            return;
        }
        scene.Result = "";
        Diary.Awaiting = Diary.Entries.Count - 1;
        AwaitChoice("life", scene.Body, options.Select(o => o.Label).ToArray());
    }

    void ResolveOption(Experience scene, EventOption option)
    {
        var peer = scene.Peer is int id ? World.Students[id] : null;
        scene.Answer = option.Label;
        scene.Result = RenderScene(option.Result, peer);
        var before = option.Effect == null ? null : PublicSnapshot.Capture(World, peer?.Id);
        ApplyEffect(option.Effect, peer);
        scene.Changes.AddRange(Measure(before, option.Label, peer?.Id));
    }

    void WeeklyEvents()
    {
        var w = World;
        w.RemainingEvents ??= RollWeeklyEvents();
        while (w.RemainingEvents.Count > 0)
        {
            var e = EventLibrary.All[w.RemainingEvents[0]];
            w.RemainingEvents.RemoveAt(0);
            if (!Available(e, Now)) continue;
            var peer = Actor(e);
            if (peer != null || e.Cast == "none") OfferLifeEvent(e, peer);
            if (w.Pending != null) return;
        }
        w.RemainingEvents = null;
    }

    List<string> RollWeeklyEvents()
    {
        List<string> rolled = [];
        var policy = World.Player.Policy.Values();
        foreach (var e in EventLibrary.All.Values)
        {
            if (e.Source is not ("calendar" or "life") || !Available(e, Now)) continue;
            double probability = e.Chance;
            if (e.Source == "life")
            {
                int focus = e.Focus < 0 ? 2 : policy[e.Focus];
                if (focus == 0) continue;
                bool sequel = e.Requires != null && EventLibrary.All[e.Requires].Follows?.Contains(e.Id) == true;
                probability *= (sequel ? 0.042 : 0.005) * focus;
            }
            if (Diary.Random.Chance(probability)) rolled.Add(e.Id);
        }
        return rolled;
    }

    public static List<Experience> AlbumMemories(IEnumerable<Experience> entries)
    {
        var memories = new List<Experience>();
        foreach (var year in entries.GroupBy(e => Math.Max(0, e.Week - 1) / 52))
        {
            var ranked = year.OrderByDescending(e => e.Importance).ThenByDescending(e => e.Answer.Length > 0)
                .DistinctBy(e => e.Id).ToArray();
            var bookends = year.Where(e => e.Id == "door" || e.Id == "ribbons" && e.Week == 156);
            var selection = bookends.Concat(ranked.DistinctBy(e => e.Category)).Concat(ranked)
                .DistinctBy(e => e.Id).Take(8);
            memories.AddRange(selection.OrderBy(e => e.Week));
        }
        return memories;
    }
}
