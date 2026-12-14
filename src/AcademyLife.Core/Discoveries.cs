namespace AcademyLife.Core;

// These are disclosures, not rolls. Reading or skipping their presentation never trains a student.
public sealed class StudentKnowledge
{
    public HashSet<int> Fields { get; init; } = [];
    public bool Personality { get; set; }
    public bool School { get; set; }
    public bool Organization { get; set; }
}

public sealed partial class CampaignState
{
    public StudentKnowledge Knowledge { get; init; } = new();
}

public sealed partial class Campaign
{
    public const string Unknown = "未判明";
    public Academy? KnownSchool => State.Knowledge.School ? Catalog.Campus.Academies[Player.School] : null;
    public string OrganizationName => State.Knowledge.Organization ? Org(Player) : "未定";
    public string OrganizationDescription => State.Knowledge.Organization ?
        Curriculum.Discovery.OrganizationDescriptions[Player.Organization] : "所属は入学後に決まります。";
    public string Talent(int stat) => State.Knowledge.Fields.Any(f => Rules.Focuses[f].Stats.Contains(stat)) ?
        StudentAssessment.TalentRank(Player.Talent[stat]) : "？";

    public string StrengthSummary()
    {
        var known = State.Knowledge.Fields.Order().SelectMany(f => Rules.Focuses[f].Stats).ToArray();
        if (known.Length == 0) return "今の得意分野　未判明　　　成長適性　未判明";
        int best = known.MaxBy(i => Player.Skills[i]);
        int talent = known.MaxBy(i => Player.Talent[i]);
        string prefix = known.Length == Player.Skills.Length ? "" : "判明分　";
        return $"{prefix}得意　{Catalog.Campus.Skills[best]} {Player.Skills[best]:0.#}　　成長適性　{Catalog.Campus.Skills[talent]} {Talent(talent)}";
    }

    static string Aptitude(double value) => StudentAssessment.TalentRank(value) switch
    {
        "S" or "A" => "伸びやすい",
        "B" or "C" => "標準的",
        _ => "伸びはゆっくり"
    };

    public string FieldSummary(int index)
    {
        var field = Rules.Focuses[index];
        if (!State.Knowledge.Fields.Contains(index)) return $"{field.Name}　得意 ？　成長適性 ？";
        int best = field.Stats.MaxBy(i => Player.Skills[i]);
        return $"{field.Name}　得意 {Catalog.Campus.Skills[best]}　成長適性 {Aptitude(field.Stats.Average(i => Player.Talent[i]))}";
    }

    void Discover()
    {
        var config = Curriculum.Discovery;
        if (config.Activities.Length != Rules.Focuses.Length || config.OrganizationDescriptions.Length != Catalog.Campus.Organizations.Length ||
            config.FirstPeriod < 1 || config.PracticeRequired < 1 || config.AssessmentPeriod < config.FirstPeriod ||
            config.AssessmentPeriod >= Rules.BirthPeriods || config.SchoolDecisionPeriod < 1 ||
            config.SchoolDecisionPeriod >= Rules.BirthPeriods)
            throw new InvalidDataException("discovery.json の発見時期・経験数・対象分野を確認してください。");

        if (State.Childhood >= config.FirstPeriod)
        {
            bool assess = State.Childhood >= config.AssessmentPeriod;
            int[] found = Enumerable.Range(0, Rules.Focuses.Length)
                .Where(f => !State.Knowledge.Fields.Contains(f) && (assess || Growth.Practice[f] >= config.PracticeRequired)).ToArray();
            State.Knowledge.Fields.UnionWith(found);
            if (found.Length > 0 && assess)
            {
                // One brief report for all untested fields. The full breakdown remains on the desk.
                int best = Enumerable.Range(0, Player.Skills.Length).MaxBy(i => Player.Skills[i]);
                string groups = string.Join("　", found.Select(f => Rules.Focuses[f].Name + " " +
                    StudentAssessment.TalentRank(Rules.Focuses[f].Stats.Average(i => Player.Talent[i]))));
                Highlight("進学前の適性検査", $"検査で残りの分野も分かった。今いちばん得意なのは{Catalog.Campus.Skills[best]}。\n成長適性　{groups}", "talent.report");
            }
            else foreach (int index in found)
            {
                var field = Rules.Focuses[index];
                int best = field.Stats.MaxBy(i => Player.Skills[i]);
                double aptitude = field.Stats.Average(i => Player.Talent[i]);
                Narrate("talent.discovery", facts: new()
                {
                    ["activity"] = config.Activities[index], ["discovery"] = field.Name,
                    ["strength"] = Catalog.Campus.Skills[best], ["aptitude"] = Aptitude(aptitude) + "（" + StudentAssessment.TalentRank(aptitude) + "）"
                });
                Log(FieldSummary(index));
            }
        }
        if (!State.Knowledge.School && State.Childhood >= config.SchoolDecisionPeriod)
        {
            State.Knowledge.School = true;
            Narrate("school.decision");
            Log($"進学先は{KnownSchool!.Name}に決まった。");
        }
    }

    internal void RestoreKnowledge()
    {
        bool admitted = State.Phase != LifePhase.出生;
        State.Knowledge.Personality = admitted || Player.Profile.Memories.Count != 0;
        State.Knowledge.School = admitted || State.Childhood >= Curriculum.Discovery.SchoolDecisionPeriod;
        State.Knowledge.Organization = admitted;
        for (int i = 0; i < Rules.Focuses.Length; i++)
            if (admitted || State.Childhood >= Curriculum.Discovery.AssessmentPeriod ||
                State.Childhood >= Curriculum.Discovery.FirstPeriod && Growth.Practice[i] >= Curriculum.Discovery.PracticeRequired)
                State.Knowledge.Fields.Add(i);
        // A v0.8 prompt may already be queued, or skipped and waiting for input.
        // Keep the recorded lines and replace only its old numeric choice hints.
        int pending = State.Stories.FindLastIndex(e => e.Context.Choices.Length != 0 && e.Context.Answer == "");
        if (pending >= 0)
        {
            var story = State.Stories[pending];
            State.Stories[pending] = story with
            {
                Context = story.Context with { Choices = Options(StoryBook.Default[story.Context.Id]) }
            };
        }
        State.Version = 9;
    }
}

