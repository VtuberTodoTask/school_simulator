using System.Text.Json;
using System.Text.Json.Nodes;
using AcademyLife.Core;
using Xunit;

namespace AcademyLife.Tests;

public class GrowthTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ForecastMatchesEveryStudentsWeeklyTrainingBeforeCompetition(int focus)
    {
        var game = Simulation.Enroll(51, "検証生", "その他");
        var w = game.World;
        game.SetPolicy(WeeklyPolicy.For(focus));
        var before = w.Students.Select(s => (Skills: s.Skills.ToArray(), Condition: WeeklyGrowth.Condition(s))).ToArray();
        game.AdvanceWeek();
        Assert.Equal("strategy", w.Pending?.Kind);
        foreach (var student in w.Students)
        {
            var opening = before[student.Id];
            var copy = new Student { Skills = opening.Skills, Talent = student.Talent };
            for (int i = 0; i < 16; i++)
            {
                double forecast = WeeklyGrowth.Predict(copy, student.Policy, i, opening.Condition);
                Assert.True(forecast > 0);
                Assert.Equal(opening.Skills[i] + forecast, student.Skills[i], 10);
            }
        }
        Assert.Equal(16, w.CurrentReport!.Transactions.Count(t => t.Cause.StartsWith("週間育成")));
        var skills = w.Player.Skills.ToArray();
        game.AdvanceWeek();
        Assert.Equal(skills, w.Player.Skills);
    }

    [Theory]
    [InlineData(20, 40, 50, 60, 70, 75, 85)]
    [InlineData(40, 60, 70, 75, 85, 85, 95)]
    [InlineData(60, 75, 85, 85, 95, 90, 100)]
    public void StandardHealthyStudentCanReachTheThreeYearTargets(int initial,
        int firstMin, int firstMax, int secondMin, int secondMax, int finalMin, int finalMax)
    {
        var student = new Student();
        student.Skills[0] = initial;
        student.Talent[0] = 1;
        var focus = WeeklyPolicy.For(0);
        for (int year = 1; year <= 3; year++)
        {
            for (int week = 0; week < 52; week++)
                student.Skills[0] += WeeklyGrowth.Predict(student, focus, 0, WeeklyGrowth.Condition(student));
            var (min, max) = year switch { 1 => (firstMin, firstMax), 2 => (secondMin, secondMax), _ => (finalMin, finalMax) };
            // The design targets are stated to the nearest whole skill point.
            Assert.InRange((int)Math.Round(student.Skills[0]), min, max);
        }
    }

    [Fact]
    public void SharedSkillsAndConditionUseOneWorkloadAndOneBand()
    {
        var p = new Student { Health = 90, Fatigue = 15 };
        Array.Fill(p.Talent, 1);
        double Growth(int focus) => WeeklyGrowth.Predict(p, WeeklyPolicy.For(focus), 6, WeeklyGrowth.Condition(p));
        double baseGain = Growth(0);
        Assert.Equal(baseGain * 5, Growth(2), 10);
        Assert.Equal(Growth(2), Growth(3));
        Assert.Equal(1, WeeklyGrowth.Band(69.99));
        Assert.Equal(.65, WeeklyGrowth.Band(70));
        Assert.Equal(.30, WeeklyGrowth.Band(90));
        p.Skills[6] = 99.999;
        Assert.Equal(100, p.Skills[6] + Growth(3));
        p.Skills[6] = 100;
        Assert.Equal(0, Growth(3));
        p.Skills[6] = 15;
        p.Health = 30;
        p.Fatigue = 95;
        p.Recovery = 2;
        Assert.InRange(Growth(0), double.Epsilon, baseGain * .8);
    }

    [Fact]
    public void VersionFiveDiscardsOnlyRetiredCapsAndPreservesPastAlbums()
    {
        var dir = Directory.CreateTempSubdirectory("academy-growth-v5-");
        try
        {
            var storage = new Storage(dir.FullName);
            var source = Simulation.Enroll(49, "検証生", "その他").World;
            var doc = JsonSerializer.SerializeToNode(source, Catalog.Json)!.AsObject();
            doc["schemaVersion"] = 5;
            foreach (var student in doc["students"]!.AsArray())
                student!["cap"] = student["skills"]!.DeepClone();
            string json = doc.ToJsonString();
            File.WriteAllText(Path.Combine(dir.FullName, "current.json"), json);
            var game = storage.Load();
            Assert.Equal(JsonSerializer.Serialize(source, Catalog.Json), JsonSerializer.Serialize(game.World, Catalog.Json));
            game.AdvanceWeek();
            Assert.True(game.World.Player.Skills[0] > source.Player.Skills[0]);
            while (game.World.Record == null)
                if (game.World.Pending != null) game.Answer(0); else game.AdvanceWeek();
            var oldRecord = game.World.Record with { FinalSkills = source.Player.Skills };
            storage.Archive(oldRecord);
            Assert.Equal(oldRecord.FinalSkills, Assert.Single(storage.Album()).FinalSkills);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void StudyCanQualifyForTheResearchNotebookAfterChangingFocus()
    {
        var condition = EventLibrary.All["portfolio"].When!;
        var p = new Student { Policy = WeeklyPolicy.For(1) };
        Array.Fill(p.Talent, 1);
        p.Skills[0] = 68;
        Assert.False(condition.MeetsFocus(p, 0));
        for (int week = 0; week < 6; week++)
            p.Skills[0] += WeeklyGrowth.Predict(p, WeeklyPolicy.For(0), 0, 1);
        Assert.True(condition.MeetsFocus(p, 0));
    }
}
