using System.Security.Cryptography;
using System.Text.Json;

namespace AcademyLife.Core;

public record CourseBattle(int Period, string Event, bool Match, int Winner, Performance Player, List<Performance> Participants);
public record Graduation(int Seed, string Name, string Gender, string School, PublicBackground Background, string Gift, string Rarity,
    int GiftRank, double[] Talents, double[] Entry, double[] Final, List<PhaseStats> Checkpoints, Dictionary<string, int> Skills,
    List<FocusChange> FocusHistory, string Organization, string? Buddy, string? BuddyRelation, string Role, string Protagonist, string Friend,
    List<CourseBattle> Battles, string Scenario, bool Encountered, List<InterventionRecord> Interventions, string WorldEnding,
    string PersonalEnding, string[] Achievements, int Goals)
{
    public string[] Relationships { get; init; } = [];
    public List<LogEntry> IncidentHistory { get; init; } = [];
}
public sealed partial class CampaignState
{
    public int SeenHighlights { get; set; }
}
public sealed partial class Campaign
{
    public PublicBackground Background => Player.Profile.BirthId == "sealed"
        ? Player.Profile.Public() with { Birth = "封印された資質", BirthDescription = "出生時に封印の痕跡が見つかった。" }
        : Player.Profile.Public();
    public Graduation Album()
    {
        if (State.Phase != LifePhase.エピローグ) throw new InvalidOperationException("卒業前です。");
        return new(World.Seed, Player.Name, Player.Gender, Catalog.Campus.Academies[Player.School].Name, Background,
            Growth.Gift.Name, Growth.Gift.Rarity, Growth.Rank, [.. Player.Talent], [.. World.InitialSkills], [.. Player.Skills],
            State.Checkpoints, Growth.Arts.ToDictionary(x => Curriculum.ByArt[x.Key].Name, x => x.Value), State.FocusHistory,
            Catalog.Campus.Organizations[Player.Organization], NameOf(State.Buddy),
            State.Buddy is int id ? $"信頼{World.Link(Player.Id, id).Trust:0}・恋愛{World.Link(Player.Id, id).Love:0}" : null,
            Role, NameOf(World.Story.Hero)!, NameOf(World.Story.Friend)!,
            World.Battles.Select(b => new CourseBattle(b.Request.Week, b.Request.Event, b.Request.Match, b.Winner,
                b.Performances.Single(p => p.Student == Player.Id), b.Performances)).ToList(),
            Incident.Name, State.Encountered, State.Interventions, World.Story.Ending, State.PersonalEnding,
            State.Achievements.Order(StringComparer.Ordinal).ToArray(), State.Goals)
        {
            Relationships = World.Relations.Values.Where(r => r.From == Player.Id)
                .OrderByDescending(r => r.Trust).ThenBy(r => r.To).Take(3)
                .Select(r => $"{NameOf(r.To)}　信頼 {r.Trust:0}・相手の信頼 {World.FindRelation(r.To, Player.Id)?.Trust:0}　交流 {r.Meetings}回")
                .ToArray(),
            IncidentHistory = [.. World.Story.History]
        };
    }
    public string? NameOf(int? id) => id.HasValue ? World.Students[id.Value].Name : null;
}

public sealed class CampaignStore(string? root = null)
{
    readonly string dir = Path.Combine(root ?? Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "AcademyLife"), "v07");
    string Slot => Path.Combine(dir, "current.json");
    public bool HasSave => File.Exists(Slot);
    static T Read<T>(string file) => JsonSerializer.Deserialize<T>(File.ReadAllText(file), Catalog.Json) ?? throw new InvalidDataException(file);
    public void Save(Campaign game)
    {
        Remember(game);
        if (game.State.Phase == LifePhase.エピローグ)
        {
            var record = game.Album();
            var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(record, Catalog.Json));
            Storage.Write(Path.Combine(dir, "album", Convert.ToHexString(hash) + ".json"), record);
        }
        Storage.Write(Slot, game.State);
    }
    public void Remember(Campaign game)
    {
        // Each unlock is its own immutable file; parallel runs only add facts.
        void Unlock(string category, string value)
        {
            string key = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
            string path = Path.Combine(dir, category, key + ".json");
            if (!File.Exists(path)) Storage.Write(path, value);
        }
        foreach (string title in game.State.Achievements) Unlock("achievements", title);
        if (game.State.Encountered) Unlock("encounters", Coup.Definition.Id);
    }
    IEnumerable<string> Files(string section)
    {
        string folder = Path.Combine(dir, section);
        return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json").OrderByDescending(File.GetLastWriteTimeUtc) : [];
    }
    public string[] Encounters() => Files("encounters").Select(Read<string>).Distinct().ToArray();
    public string[] Achievements() => Files("achievements").Select(Read<string>).Distinct().ToArray();
    public Graduation[] Albums() => Files("album").Select(Read<Graduation>).ToArray();
    public Campaign Load()
    {
        var s = Read<CampaignState>(Slot);
        if (s.Version != 7 || s.World.SchemaVersion != 7 || s.Growth.Count != s.World.Students.Count ||
            s.World.PlayerId < 0 || s.World.PlayerId >= s.Growth.Count || s.SeenHighlights < 0 ||
            s.SeenHighlights > s.Highlights.Count || s.ArenaTick is < 0 or > Arena.Limit ||
            s.World.Students.Where((p, i) => p.Id != i || p.Skills.Length != 16 || p.Talent.Length != 16).Any() ||
            !Enum.IsDefined(s.Phase) || s.Growth.Any(d => !Curriculum.ByGift.ContainsKey(d.GiftId) ||
                d.Rank is < 1 or > 3 || d.Focus is < 0 or >= 5 || d.Practice.Length != 5 ||
                d.Arts.Any(a => !Curriculum.ByArt.ContainsKey(a.Key) || a.Value is < 1 or > 5)))
            throw new InvalidDataException("v0.7の育成記録を読み込めません。");
        return new(s);
    }
}
