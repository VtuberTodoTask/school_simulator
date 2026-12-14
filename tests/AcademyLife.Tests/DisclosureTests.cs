using System.Text.Json;
using AcademyLife.Core;
using Xunit;
using static AcademyLife.Tests.StoryTests;

namespace AcademyLife.Tests;

public sealed class DisclosureTests
{
    static StoryEvent At(Campaign c, string id)
    {
        Play(c, () => c.State.CurrentStory?.Context.Id == id);
        return c.State.CurrentStory!;
    }

    [Fact]
    public void BirthAndChildhoodHistoryCannotIdentifySchoolOrUndiscoveredTraits()
    {
        var c = Start();
        var birth = Assert.Single(c.State.Stories).Context;
        Assert.Equal("検証生", birth.Cast["player"].Name);
        Assert.Equal(c.Background.Origin, birth.Values["origin"]);
        Assert.Equal(c.Player.Gender, birth.Values["gender"]);
        Assert.NotEmpty(birth.Values["birth"]);
        Assert.Null(birth.Cast["player"].Personality);
        Assert.Empty(c.Background.Traits);
        Assert.Equal(Campaign.Unknown, c.Background.Alignment);
        Assert.Equal("未発覚", birth.Values["gift"]);
        Assert.Empty(birth.Values["giftId"]);
        Assert.Null(c.KnownSchool);
        Assert.Null(c.NextMatch());
        Assert.Empty(c.IncidentNotes());
        Assert.Contains("未判明", c.StrengthSummary());
        Assert.All(Enumerable.Range(0, 16), i => Assert.Equal("？", c.Talent(i)));

        var choice = At(c, "childhood.choice");
        Assert.Null(choice.Context.Cast["player"].Personality);
        Assert.All(choice.Context.Choices, o =>
        {
            Assert.NotEmpty(o.Label);
            Assert.Empty(o.Condition);
            Assert.Empty(o.Hint);
            Assert.DoesNotMatch(@"[+\d%]", o.Label);
        });
        var option = Catalog.Childhood[c.State.ChildhoodChoice!].Options[1];
        c.SkipEvent();
        c.Recall(1);
        Assert.True(c.State.Knowledge.Personality);
        Assert.Contains(option.Trait, c.Background.Traits);
        var result = At(c, "childhood.result");
        Assert.NotNull(result.Context.Cast["player"].Personality);
        Assert.Contains(option.Trait, Assert.Single(result.Scenes).Text);
        Assert.Contains(option.Skill, c.State.Stories.Single(e => e.Context.Id == "childhood.choice").Context.Result);

        var entry = At(c, "school.entry");
        var school = c.KnownSchool!;
        Assert.Contains(school.Culture, Assert.Single(entry.Scenes).Text);
        Assert.Equal("未定", entry.Context.Cast["player"].Organization);
        Assert.All(c.State.Stories.TakeWhile(e => e.Context.Id != "school.decision"), e =>
        {
            Assert.Equal(Campaign.Unknown, e.Context.Values["school"]);
            Assert.DoesNotContain("schoolId", e.Context.Values.Keys);
            Assert.DoesNotContain("culture", e.Context.Values.Keys);
            Assert.DoesNotContain(school.Name, JsonSerializer.Serialize(e, Catalog.Json));
        });
        var org = At(c, "school.org");
        Assert.Equal(c.OrganizationName, org.Context.Cast["player"].Organization);
        Assert.Contains(c.OrganizationDescription, org.Scenes.Single().Text);
        Assert.All(c.State.Stories.Where(e => e.Context.Phase == LifePhase.出生), e => Assert.Single(e.Scenes));
        Assert.DoesNotContain(c.State.Stories, e => e.Format == StoryFormat.Log);
        Assert.Contains(c.State.News, n => n.Text.Contains("重点に練習"));
    }

    [Theory]
    [InlineData(0, .64, "伸びはゆっくり")]
    [InlineData(1, .82, "伸びはゆっくり")]
    [InlineData(2, 1.0, "標準的")]
    [InlineData(3, 1.1, "標準的")]
    [InlineData(4, 1.5, "伸びやすい")]
    public void PracticeRevealsTheTrainedFieldAndAssessmentCoversTheRest(int focus, double aptitude, string label)
    {
        var c = Start(99, focus);
        var rules = Curriculum.Discovery;
        var field = Curriculum.Rules.Focuses[focus];
        foreach (var i in field.Stats) c.Player.Talent[i] = aptitude;
        c.Player.Skills[field.Stats[^1]] = 95;
        Play(c, () => c.State.Childhood == 1);
        Assert.Empty(c.State.Knowledge.Fields);
        var found = At(c, "talent.discovery");
        Assert.Equal(Math.Max(rules.FirstPeriod, rules.PracticeRequired), found.Context.Period);
        Assert.Equal(focus, Assert.Single(c.State.Knowledge.Fields));
        Assert.Equal(StoryFormat.Simple, found.Format);
        var text = Assert.Single(found.Scenes).Text;
        Assert.Contains(rules.Activities[focus], text);
        Assert.Contains(Catalog.Campus.Skills[field.Stats[^1]], text);
        Assert.Contains(label, text);
        Assert.Contains(StudentAssessment.TalentRank(aptitude), text);
        Assert.Equal(Campaign.Unknown, found.Context.Values["bestStat"]);
        for (int i = 0; i < 16; i++)
            Assert.Equal(field.Stats.Contains(i) ? StudentAssessment.TalentRank(aptitude) : "？", c.Talent(i));

        var report = At(c, "talent.report");
        Assert.Equal(rules.AssessmentPeriod, report.Context.Period);
        Assert.Equal(Curriculum.Rules.Focuses.Length, c.State.Knowledge.Fields.Count);
        Assert.All(Enumerable.Range(0, 16), i => Assert.Equal(StudentAssessment.TalentRank(c.Player.Talent[i]), c.Talent(i)));
        Assert.Null(c.KnownSchool);
        Assert.Equal(rules.SchoolDecisionPeriod, At(c, "school.decision").Context.Period);
        Assert.NotNull(c.KnownSchool);
        Assert.False(c.State.Knowledge.Organization);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(9)]
    public void ResumeKeepsOnlyDiscoveriesAlreadyMade(int version)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var c = Start();
            At(c, "talent.discovery");
            var store = new CampaignStore(root.FullName);
            var expected = c.StrengthSummary();
            if (version == 8)
            {
                c.State.Version = 8;
                c.State.Knowledge.Fields.Clear();
                File.WriteAllText(Path.Combine(root.CreateSubdirectory("v08").FullName, "current.json"),
                    JsonSerializer.Serialize(c.State, Catalog.Json));
            }
            else store.Save(c);
            var loaded = store.Load();
            Assert.Equal(9, loaded.State.Version);
            Assert.Equal(1, Assert.Single(loaded.State.Knowledge.Fields));
            Assert.Equal(expected, loaded.StrengthSummary());
            Assert.Null(loaded.KnownSchool);
            Assert.False(loaded.State.Knowledge.Personality);
            Assert.False(loaded.State.Knowledge.Organization);
            Assert.Equal("talent.discovery", loaded.State.CurrentStory!.Context.Id);
            Play(loaded);
            Assert.Single(loaded.State.Stories, e => e.Context.Id == "talent.discovery");
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void ABriefReaderLockCannotLoseStoryProgressOnWindows()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CampaignStore(root.FullName);
            var c = Start();
            store.Save(c);
            c.NextLine(true);
            using var reader = File.OpenRead(Path.Combine(root.FullName, "v09", "current.json"));
            var release = new Thread(() =>
            {
                Thread.Sleep(40);
                reader.Dispose();
            });
            release.Start();
            try { store.Save(c); }
            finally { release.Join(); }
            var loaded = store.Load();
            Assert.Equal(1, loaded.State.StoryIndex);
            Assert.Single(loaded.State.ReadKeys);
            Assert.Single(loaded.State.Stories);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void TimetableLeadsToSavedRosterBeforeTheArenaAndExplainsAbsence()
    {
        var c = Start();
        var entry = At(c, "school.entry");
        var notice = c.NextMatch()!;
        Assert.Equal(1, notice.Week);
        Assert.Contains(notice.ToString(), entry.Scenes.Single().Text);
        var preview = At(c, "battle.preview");
        Assert.Equal(StoryFormat.Match, preview.Format);
        var match = preview.Context.Match!;
        Assert.True(match.IsMatch);
        var request = c.World.StagedBattle!;
        Assert.Equal(notice.Reason, match.Reason);
        Assert.Contains("負傷はありません", match.Risk);
        Assert.Equal(request.Teams[0].Select(i => c.World.Students[i].Name), match.Allies);
        Assert.Equal(request.Teams[1].Select(i => c.World.Students[i].Name), match.Rivals);
        Assert.Throws<InvalidOperationException>(() => c.CurrentArena());
        c.SkipEvent();
        c.FinishBattle();
        var next = Curriculum.Rules.MatchInterval;
        Play(c, () => c.World.Weeks == next - 1 && !c.Waiting);
        Assert.Equal(next, c.NextMatch()!.Week);
        Assert.Contains(c.State.News, n => n.Week == c.State.Period && n.Text.Contains(c.NextMatch()!.Date));
        c.Player.Recovery = 2;
        Assert.Contains("欠席", c.NextMatch()!.Attendance);
        Assert.Contains("療養", At(c, "battle.absent").Summary);
        Assert.Null(c.World.StagedBattle);
        Assert.Contains(preview, c.State.Stories);
        Assert.Equal(1, c.Growth.Matches);
    }

    [Fact]
    public void JournalShowsOnlyPublicEventsAndQualitativeInterventionRequirements()
    {
        var c = Start();
        At(c, "coup.omen");
        Assert.DoesNotContain(Coup.Definition.Name, c.IncidentNotes());
        var outbreak = At(c, "coup.outbreak");
        var notes = c.IncidentNotes().ToArray();
        Assert.Contains(Coup.Definition.Cause, notes);
        Assert.Contains(notes, s => s.Contains(Coup.Definition.CouncilClaim));
        Assert.Contains(notes, s => s.Contains(Coup.Definition.DisciplineClaim));
        Assert.Contains(notes, s => s.Contains(outbreak.Context.Cast["buddy"].Name));
        Assert.Contains(notes, s => s.Contains(c.Role));
        Assert.DoesNotContain(notes, n => n.Contains("今回の課題"));
        var decision = At(c, "coup.decision");
        Assert.Contains(c.IncidentNotes(), n => n.Contains(Coup.Definition.Dilemmas[0]));
        Assert.All(decision.Context.Choices, o =>
        {
            Assert.NotEmpty(o.Hint);
            Assert.Equal(o.Enabled, o.Condition.Length == 0);
            Assert.DoesNotMatch(@"[+\d%]", o.Label + o.Condition + o.Hint);
        });
        Assert.Contains(decision.Context.Choices, o => !o.Enabled);
        var preview = At(c, "battle.preview");
        Assert.False(preview.Context.Match!.IsMatch);
        Assert.Contains("療養", preview.Context.Match.Risk);
        Assert.DoesNotContain(Coup.Definition.Dilemmas[1], c.IncidentPrompt);
        Assert.DoesNotContain("problem", preview.Context.Values.Keys);
        var result = At(c, "coup.result");
        Assert.Contains(c.IncidentNotes(), n => n.Contains(result.Summary));
        Assert.DoesNotContain(c.IncidentNotes(), n => n.Contains(Coup.Definition.Dilemmas[1]));
        Play(c, () => c.State.Rounds == 3 && c.State.CurrentStory?.Context.Id == "coup.result");
        Assert.NotEmpty(c.World.Story.Ending);
        Assert.DoesNotContain(c.IncidentNotes(), n => n.Contains(c.World.Story.Ending));
        At(c, "coup.resolution");
        Assert.Contains(c.World.Story.Ending, c.IncidentNotes());
        Assert.Equal(3, c.IncidentNotes().Count(s => s.Contains("選んだ行動")));
    }

    [Fact]
    public void MilestonesStayInTheAlbumEvenWhenSkipped()
    {
        var c = Start(43, 4);
        Play(c, route: "accord");
        var album = c.Album();
        foreach (var id in new[] { "birth", "growth.gift", "growth.peak", "school.decision", "school.entry",
            "school.org", "char.buddy", "coup.outbreak", "graduation", "epilogue" })
            Assert.Contains(album.Stories, e => e.Context.Id == id && e.Format == StoryFormat.Milestone);
        Assert.Equal(album.Battles.Count, album.Stories.Count(e => e.Format == StoryFormat.Match));
        Assert.Empty(c.State.ReadKeys);
    }
}

