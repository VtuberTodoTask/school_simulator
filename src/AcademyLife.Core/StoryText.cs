using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AcademyLife.Core;

[JsonConverter(typeof(JsonStringEnumConverter<StoryFormat>))]
public enum StoryFormat { Adv, Simple, Milestone, Match, Log }
public record StoryMatch(string[] Allies, string[] Rivals, bool IsMatch, string Reason, string Purpose,
    string Rules, string Risk);
public record StoryActor(int Id, string Name, string Organization, string Appearance,
    Temperament? Personality, string Alignment);
public record StoryBond(int From, int To, double Trust, double Love, double Hostility, double Dislike, int Meetings);
public record StoryOption(string Id, string Label, string Condition, string Hint, bool Enabled);
public record StoryContext(string Id, LifePhase Phase, int Period, int? Peer, Dictionary<string, StoryActor> Cast,
    Dictionary<string, string> Values, StoryOption[] Choices, StoryBond[] Bonds, string[] Related,
    string Answer = "", string Result = "")
{
    public string[] Notes { get; init; } = [];
    public StoryMatch? Match { get; init; }
}
public record StoryLine(string Id, string Speaker, string Text, string Expression, string Background, string Effect,
    string ReadKey, string Icon = "");
public record StoryEvent(string Title, string Summary, string Category, int Importance, string Background,
    StoryContext Context, StoryLine[] Scenes, StoryFormat Format = StoryFormat.Adv);

public record SceneDefinition(string Id, string Text, string Speaker = "", string Expression = "",
    string Background = "", string Effect = "", string Branch = "", string[]? When = null, string Icon = "");
public record StoryDefinition(string Id, string Title, string Category, int Importance, string Background,
    string Summary, string[] Roles, SceneDefinition[] Scenes, string[]? When = null, int MaxCount = int.MaxValue,
    int Cooldown = 0, string? Requires = null, string[]? Choices = null, StoryFormat Format = StoryFormat.Adv);

public interface IEventTextProvider
{
    StoryLine[] Render(StoryContext context);
}

// Only authored conditions are interpreted. Expressions cannot invoke simulation methods.
public sealed class StoryBook
{
    readonly Dictionary<string, StoryDefinition> definitions = [];
    public StoryDefinition this[string id] => definitions.TryGetValue(id, out var d) ? d :
        throw new InvalidDataException($"未定義のイベント {id}");
    public IEnumerable<StoryDefinition> All => definitions.Values;
    public static StoryDefinition[] Parse(string json) => JsonSerializer.Deserialize<StoryDefinition[]>(json,
        new JsonSerializerOptions(Catalog.Json) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow })
        ?? throw new InvalidDataException("イベント配列が必要です。");

    static readonly string[] CastKeys = ["player", "peer", "buddy", "council", "discipline", "hero", "friend", "close"];
    static readonly HashSet<string> Numbers = new(("period stage round trust love hostility dislike reverseTrust reverseLove meetings " +
        "peerCuriosity peerDiscipline peerAmbition peerSociability bestValue matches fields wins involvement hits supports recovery").Split(' '));
    static readonly HashSet<string> Strings = new(("school org peerOrg alignment role hasBuddy sameCloseBuddy encountered hasPrevious " +
        "stance buddyStance closeStance peerStance peerGoal peerGift peerBest past gift giftId rank skills bestStat " +
        "outcome route result problem previous briefing ending aftermath personal career detail sceneTitle choice trait skill memory " +
        "gender origin birth culture schoolId activity discovery aptitude strength schedule focus reason purpose rules risk allies rivals").Split(' '));
    static readonly Regex Variable = new(@"\{([\w.:]+)\}", RegexOptions.CultureInvariant);
    static readonly Regex Comparison = new(@"^([\w.:]+)(>=|<=|!=|=|>|<)([^<>=!]+)$", RegexOptions.CultureInvariant);
    // Keep authoring errors visible to the client's data-error handler.
    static readonly Lazy<StoryBook> Library = new(() => new StoryBook(Directory.GetFiles(
        Path.Combine(AppContext.BaseDirectory, "data", "adv"), "*.json").Order(StringComparer.Ordinal)
        .SelectMany(path => Parse(File.ReadAllText(path)))));
    public static StoryBook Default => Library.Value;
    public StoryBook(IEnumerable<StoryDefinition> events)
    {
        foreach (var d in events)
            if (string.IsNullOrWhiteSpace(d.Id) || !definitions.TryAdd(d.Id, d))
                throw new InvalidDataException($"イベントIDが空または重複 {d.Id}");
        foreach (var d in All) Validate(d);
    }
    void Validate(StoryDefinition d)
    {
        void Check(bool ok, string value)
        {
            if (!ok) throw new InvalidDataException($"{d.Id} の定義を確認してください。{value}");
        }
        Check(Enum.IsDefined(d.Format) && d.Roles != null && d.Scenes is { Length: > 0 } && d.Importance > 0 && d.MaxCount > 0 &&
            d.Cooldown >= 0 && !string.IsNullOrWhiteSpace(d.Category), "基本情報");
        foreach (var role in d.Roles!) Check(CastKeys.Contains(role), role);
        var chain = new HashSet<string> { d.Id };
        for (var parent = d.Requires; parent != null; parent = this[parent].Requires)
            Check(chain.Add(parent), "前提が循環しています。");
        // The script points to choices owned by Core. It cannot add, hide or reorder actions.
        string[] expected = d.Id switch
        {
            "childhood.choice" => ["childhood"],
            "coup.decision" => Coup.Definition.Routes.Select(r => r.Id).ToArray(),
            _ => []
        };
        Check((d.Choices ?? []).SequenceEqual(expected), "選択肢の参照先・順序");
        Check(d.Format != StoryFormat.Log || expected.Length == 0, "選択を含むイベントはログにできません。");
        void Key(string key)
        {
            Check(Strings.Contains(key) || Numbers.Contains(key) || d.Roles.Contains(key) ||
                key.StartsWith("skill:") && Curriculum.ByArt.ContainsKey(key[6..]) ||
                key.StartsWith("past:") && definitions.ContainsKey(key[5..]), key);
        }
        void Conditions(string[]? when)
        {
            foreach (string condition in when ?? [])
            {
                var match = Comparison.Match(condition);
                Check(match.Success, condition);
                string key = match.Groups[1].Value, op = match.Groups[2].Value, rhs = match.Groups[3].Value;
                Key(key);
                bool numeric = Numbers.Contains(key) || key.StartsWith("skill:");
                if (numeric) Check(double.TryParse(rhs, CultureInfo.InvariantCulture, out double n) && double.IsFinite(n), condition);
                else Check(op is "=" or "!=", condition);
                if (key is "hasBuddy" or "hasPrevious" or "sameCloseBuddy" or "encountered" || key.StartsWith("past:"))
                    Check(rhs is "true" or "false", condition);
                if (key == "route") Check(Coup.Definition.Routes.Any(r => r.Id == rhs), condition);
                if (key == "giftId") Check(Curriculum.ByGift.ContainsKey(rhs), condition);
                if (key is "org" or "peerOrg") Check(Catalog.Campus.Organizations.Contains(rhs), condition);
                if (key == "role") Check(rhs is "主人公" or "友人" or "モブ" or "未定", condition);
                if (key is "stance" or "buddyStance" or "peerStance" or "closeStance")
                    Check(rhs is "改革強硬派" or "現体制支持派" or "仲介派" or "未表明", condition);
                if (key == "career") Check(rhs is "love" or "buddy" or "research" or "defense" or
                    "aid" or "athlete" or "service" or "peace", condition);
                if (key == "rank") Check(Curriculum.Ranks.Contains(rhs), condition);
                if (key == "outcome") Check(rhs is "勝利" or "敗北" or "引き分け", condition);
                if (key == "ending") Check(Coup.Definition.Endings.Contains(rhs), condition);
                if (key == "memory") Check(Catalog.Childhood.ContainsKey(rhs), condition);
                if (key == "choice") Check(Catalog.Childhood.Values.SelectMany(e => e.Options).Any(o => o.Label == rhs), condition);
            }
        }
        void Template(string template)
        {
            Check(!string.IsNullOrWhiteSpace(template), "空の文章");
            foreach (Match m in Variable.Matches(template)) Key(m.Groups[1].Value);
            Check(Variable.Replace(template, "").IndexOfAny(['{', '}']) < 0, template);
        }
        Template(d.Title); Template(d.Background); Template(d.Summary); Conditions(d.When);
        var ids = new HashSet<(string, string)>();
        foreach (var line in d.Scenes!)
        {
            Check(!string.IsNullOrWhiteSpace(line.Id) && ids.Add((line.Id, line.Branch)), line.Id);
            Check(line.Speaker == "" || d.Roles.Contains(line.Speaker), line.Speaker);
            Template(line.Text); Conditions(line.When);
            if (line.Background != "") Template(line.Background);
        }
    }

    internal static string Get(StoryContext c, string key)
    {
        if (key.StartsWith("past:")) return c.Related.Contains(key[5..]) ? "true" : "false";
        if (key.StartsWith("skill:")) return c.Values.GetValueOrDefault(key, "0");
        return c.Cast.TryGetValue(key, out var person) ? person.Name :
            c.Values.TryGetValue(key, out var value) ? value : throw new InvalidDataException($"{c.Id} で {key} は未確定です。");
    }
    internal static string Expand(StoryContext c, string template) =>
        Variable.Replace(template, m => Get(c, m.Groups[1].Value));
    internal static bool Matches(StoryContext c, string[]? conditions) => conditions == null || conditions.All(condition =>
    {
        var match = Comparison.Match(condition);
        string key = match.Groups[1].Value, op = match.Groups[2].Value, rhs = match.Groups[3].Value;
        string lhs = Get(c, key);
        int cmp = Numbers.Contains(key) || key.StartsWith("skill:") ?
            double.Parse(lhs, CultureInfo.InvariantCulture).CompareTo(double.Parse(rhs, CultureInfo.InvariantCulture)) :
            string.CompareOrdinal(lhs, rhs);
        return op switch { "=" => cmp == 0, "!=" => cmp != 0, ">" => cmp > 0, "<" => cmp < 0, ">=" => cmp >= 0, _ => cmp <= 0 };
    });
}

public sealed class FixedEventTextProvider(StoryBook book) : IEventTextProvider
{
    public StoryLine[] Render(StoryContext context)
    {
        var d = book[context.Id];
        var lines = new List<StoryLine>();
        string background = StoryBook.Expand(context, d.Background);
        foreach (var s in d.Scenes)
        {
            if (!StoryBook.Matches(context, s.When)) continue;
            if (s.Speaker != "" && !context.Cast.ContainsKey(s.Speaker))
                throw new InvalidDataException($"{d.Id} の {s.Speaker} は未登場です。");
            if (s.Background != "") background = StoryBook.Expand(context, s.Background);
            string text = StoryBook.Expand(context, s.Text);
            // Role names can change each life. Distinct narrative substitutions and revisions stay unread.
            string variant = Regex.Replace(s.Text, @"\{([\w.:]+)\}", m =>
                context.Cast.ContainsKey(m.Groups[1].Value) ? m.Value : StoryBook.Get(context, m.Groups[1].Value));
            if (lines.Count == 0 && context.Notes.Length > 0)
                variant += "\n" + string.Join("\n", context.Notes);
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(s.Speaker + "\n" + variant));
            string key = $"{d.Id}/{s.Id}/{s.Branch}/{Convert.ToHexString(hash.AsSpan(0, 12))}";
            lines.Add(new(s.Id, s.Speaker, text, s.Expression, background, s.Effect, key, s.Icon));
        }
        if (lines.Count == 0) throw new InvalidDataException($"{d.Id} に表示可能な場面がありません。");
        return [.. lines];
    }
}

