using System.Text.Json.Serialization;

namespace AcademyLife.Core;

public sealed record WeeklyPolicy(int Study, int Training, int Social, int Organization, int Rest)
{
    static readonly WeeklyPolicy[] Choices =
        [new(10, 2, 2, 2, 2), new(2, 10, 2, 2, 2), new(2, 2, 10, 2, 2), new(2, 2, 2, 10, 2), new(2, 2, 2, 2, 10)];

    public static WeeklyPolicy For(int focus) => (uint)focus < Choices.Length
        ? Choices[focus] : throw new ArgumentOutOfRangeException(nameof(focus));
    [JsonIgnore] public int Focus => this switch
    {
        { Study: 10 } => 0, { Training: 10 } => 1, { Social: 10 } => 2,
        { Organization: 10 } => 3, { Rest: 10 } => 4, _ => -1
    };
    public int[] Values() => [Study, Training, Social, Organization, Rest];
    public bool Valid() => Focus >= 0 && this == For(Focus);
}

public sealed class Student
{
    internal Student ArenaCopy()
    {
        var copy = (Student)MemberwiseClone();
        copy.Skills = [.. Skills];
        return copy;
    }
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Gender { get; set; } = "";
    public int Appearance { get; set; }
    public int Origin { get; set; }
    public LifeProfile Profile { get; set; } = new();
    public int School { get; set; }
    public int Grade { get; set; }
    public bool Graduated { get; set; }
    public double[] Skills { get; set; } = new double[16];
    public double[] Talent { get; set; } = new double[16];
    public int Curiosity { get; set; }
    public int Sociability { get; set; }
    public int Discipline { get; set; }
    public int Ambition { get; set; }
    public double RomanticInterest { get; set; }
    public int Goal { get; set; }
    public WeeklyPolicy Policy { get; set; } = WeeklyPolicy.For(0);
    public int Organization { get; set; }
    public int Rank { get; set; }
    public double Service { get; set; }
    public double Health { get; set; } = 90;
    public double Happiness { get; set; } = 65;
    public double Energy { get; set; } = 80;
    public double Fatigue { get; set; }
    public double Fame { get; set; }
    public int Recovery { get; set; }
    public int? Partner { get; set; }
    public bool EverDated { get; set; }
    public int Facility { get; set; }
    public int VisitingSchool { get; set; }
    public int Contacts { get; set; }
    public int Wins { get; set; }
    public string Candidate { get; set; } = "モブ";
    public int Involvement { get; set; }
    public bool Declined { get; set; }
    public List<string> Knowledge { get; set; } = [];
}

public sealed class Relationship
{
    public int From { get; set; }
    public int To { get; set; }
    public double Trust { get; set; }
    public double Love { get; set; }
    public double Hostility { get; set; }
    public double Dislike { get; set; }
    public int Meetings { get; set; }
    public int LastWeek { get; set; }
}

public sealed class Organization
{
    public int School { get; set; }
    public int Kind { get; set; }
    public int Activity { get; set; }
}
public record LogEntry(int Week, string Text);
public record MembershipChange(int Week, int Student, int Organization, int Rank);
public record RoleEntry(int Week, int? Hero, int? Friend);
public sealed class ScenarioState
{
    public required string Id { get; set; }
    public int Stage { get; set; }
    public int? Hero { get; set; }
    public int? Friend { get; set; }
    public string Ending { get; set; } = "";
    public List<RoleEntry> Roles { get; set; } = [];
    public List<LogEntry> History { get; set; } = [];
}
public enum Strategy { 自律, 攻撃重視, 生存重視, 支援重視, 目標重視 }
public record BattleRequest(int Week, bool Match, ulong MapSeed, int[][] Teams, Strategy Personal,
    Strategy Command, int[] Captains, string Event = "学園間対抗戦", string Reason = "両校の交流日程による出場。",
    Strategy[]? TeamStrategies = null, Strategy[]? TeamOrders = null, Dictionary<int,Strategy>? PersonalPolicies = null);
public record Performance(int Student, Strategy Used, bool Followed, double Points, int Recovery, double TrustGain,
    int Damage = 0, int Received = 0, int Attacks = 0, int Hits = 0, int Knockouts = 0, int Supports = 0,
    double Survival = 0, int Obeyed = 0, int Declined = 0, int Hp = 0, int Steps = 0);
public record Aid(int From, int To, int Amount);
public record BattleResult(BattleRequest Request, int Winner, List<Performance> Performances)
{
    public double Seconds { get; init; }
    public List<Aid> Assists { get; init; } = [];
    public Dictionary<int,List<StatChange>> Changes { get; init; } = [];
    public string Outcome => Winner < 0 ? "引き分け" : (Winner == 0 ? "青組" : "紅組") + "の勝利";
}
public enum BattleScreen { None, Running, Result }
public record Choice(string Kind, string Text, string[] Options);
public enum WeekPhase { Start, Battle, Story, Finish, Events }
public record LifeRecord(string Key, int Seed, string Name, string School, int Weeks, string Role,
    string Organization, string Rank, string Friends, string Partner, string World, string Ending,
    double[] InitialSkills, double[] FinalSkills, List<LogEntry> Events, string InitialConditions, List<RoleEntry> Roles,
    List<Experience>? Memories = null, PublicBackground? Background = null);

public sealed class WorldState
{
    public int SchemaVersion { get; set; } = 6;
    public AdmissionPhase Admission { get; set; }
    public string[] ProloguePlan { get; set; } = [];
    public BattleScreen BattleScreen { get; set; }
    public Strategy LastStrategy { get; set; }
    public Strategy LastCommand { get; set; }
    public WeekReport? CurrentReport { get; set; }
    public List<WeekReport> Reports { get; set; } = [];
    public List<string>? RemainingEvents { get; set; }
    public int ChoiceStops { get; set; }
    public Diary Diary { get; set; } = new();
    public int Seed { get; set; }
    public RandomStream Random { get; set; } = new();
    public int Weeks { get; set; }
    public int PlayerId { get; set; }
    public int SchoolRelations { get; set; } = 50;
    public List<Student> Students { get; set; } = [];
    public List<Organization> Organizations { get; set; } = [];
    public Dictionary<long, Relationship> Relations { get; set; } = [];
    public List<LogEntry> Journal { get; set; } = [];
    public List<LogEntry> SocialHistory { get; set; } = [];
    public List<MembershipChange> MembershipHistory { get; set; } = [];
    public List<BattleResult> Battles { get; set; } = [];
    public required ScenarioState Story { get; set; }
    public double[] InitialSkills { get; set; } = [];
    public string InitialConditions { get; set; } = "";
    public Choice? Pending { get; set; }
    public BattleRequest? StagedBattle { get; set; }
    public WeekPhase Phase { get; set; }
    public LifeRecord? Record { get; set; }
    [JsonIgnore] public Student Player => Students[PlayerId];
    [JsonIgnore] public IEnumerable<Student> Active => Students.Where(s => !s.Graduated);
    [JsonIgnore] public ScenarioDefinition Definition => Catalog.Scenarios.First(s => s.Id == Story.Id);
    [JsonIgnore] public int Year => Math.Min(3, Weeks / 52 + 1);
    [JsonIgnore] public int Week => Weeks == 156 ? 52 : Weeks % 52 + 1;
    public Relationship? FindRelation(int from, int to) => Relations.GetValueOrDefault(Key(from, to));
    public Relationship Link(int from, int to)
    {
        long key = Key(from, to);
        if (!Relations.TryGetValue(key, out var link))
            Relations[key] = link = new() { From = from, To = to };
        return link;
    }
    static long Key(int from, int to) => ((long)from << 32) | (uint)to;
    public void Log(string message) => Journal.Add(new(Weeks + 1, message));
    public void SocialLog(string message)
    {
        Log(message);
        SocialHistory.Add(Journal[^1]);
    }
}
