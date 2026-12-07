using System.Text.Json;
using System.Text.Json.Nodes;
using AcademyLife.Core;
using Xunit;

namespace AcademyLife.Tests;

public class BackgroundTests
{
    static string Snapshot(WorldState world) => JsonSerializer.Serialize(world, Catalog.Json);

    [Fact]
    public void EachFocusPreservesOtherActivitiesAndTheirBaseGrowth()
    {
        for (int focus = 0; focus < 5; focus++)
        {
            var policy = WeeklyPolicy.For(focus);
            Assert.Equal(focus, policy.Focus);
            for (int activity = 0; activity < 5; activity++)
            {
                Assert.Equal(activity == focus ? 10 : 2, policy.Values()[activity]);
                Assert.Equal(activity == focus ? 1.5 : 1.0, policy.GrowthMultiplier(activity));
            }
        }
        double ClassGrowth(double talent)
        {
            var game = Simulation.Enroll(54, "検証生", "その他");
            game.SetPolicy(WeeklyPolicy.For(4));
            game.World.Player.Talent[0] = talent;
            game.AdvanceWeek();
            var change = Assert.Single(game.World.CurrentReport!.Transactions, t => t.Cause == "必修授業");
            return change.After - change.Before;
        }
        double baseline = ClassGrowth(.5);
        Assert.True(baseline > 0);
        Assert.Equal(3 * baseline, ClassGrowth(1.5), 9);
    }

    [Fact]
    public void ChildhoodAndIntroductionResumeWithoutRepeatingEntryEffects()
    {
        var dir = Directory.CreateTempSubdirectory("academy-childhood-");
        try
        {
            var storage = new Storage(dir.FullName);
            var game = Simulation.BeginEnrollment(42, "検証生", "その他");
            int[] answers = [1, 2, 0];
            foreach (int answer in answers)
            {
                var w = game.World;
                string saved = Snapshot(w);
                game.AdvanceWeek();
                Assert.Equal(saved, Snapshot(w));
                storage.Save(w);
                game = storage.Load();
                Assert.Equal(saved, Snapshot(game.World));
                Assert.Throws<ArgumentOutOfRangeException>(() => game.AnswerChildhood(99));
                var scene = game.CurrentChildhood;
                var option = scene.Options[answer];
                var student = game.World.Player;
                int skill = Array.IndexOf(Catalog.Campus.Skills, option.Skill);
                double before = student.Skills[skill];
                int order = student.Profile.Order, good = student.Profile.Good;
                game.AnswerChildhood(answer);
                Assert.Equal(before + Math.Min(2, student.Cap[skill] - before), student.Skills[skill]);
                Assert.Equal((order + option.Order, good + option.Good), (student.Profile.Order, student.Profile.Good));
                Assert.Contains(option.Trait, student.Profile.Traits);
            }
            storage.Save(game.World);
            game = storage.Load();
            Assert.Equal(AdmissionPhase.Introduction, game.World.Admission);
            Assert.Equal(3, game.World.Player.Profile.Memories.Count);
            Assert.Single(game.World.Diary.Entries, e => e.Id == "door");
            Assert.Throws<InvalidOperationException>(() => game.AnswerChildhood(0));
            game.OpenSchool();
            Assert.Equal(Snapshot(Simulation.Enroll(42, "検証生", "その他", answers).World), Snapshot(game.World));
            Assert.NotEqual(Simulation.Enroll(42, "検証生", "その他").World.Player.Profile.Order, game.World.Player.Profile.Order);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void LegacyWeightsBecomeOneFocusWithoutChangingHistoricalAbilities()
    {
        var dir = Directory.CreateTempSubdirectory("academy-policy-");
        try
        {
            var w = Simulation.Enroll(45, "検証生", "その他").World;
            var json = JsonSerializer.SerializeToNode(w, Catalog.Json)!.AsObject();
            json["schemaVersion"] = 4;
            json.Remove("admission");
            json.Remove("prologuePlan");
            foreach (var s in json["students"]!.AsArray())
            {
                s!.AsObject().Remove("profile");
                s["policy"] = JsonSerializer.SerializeToNode(new WeeklyPolicy(1, 4, 4, 1, 0), Catalog.Json);
            }
            File.WriteAllText(Path.Combine(dir.FullName, "current.json"), json.ToJsonString());
            var resumed = new Storage(dir.FullName).Load().World;
            Assert.Equal(w.Random.State, resumed.Random.State);
            Assert.Equal(AdmissionPhase.Enrolled, resumed.Admission);
            Assert.All(resumed.Students, s =>
            {
                Assert.Equal(1, s.Policy.Focus);
                Assert.Null(s.Profile.OriginId);
                Assert.Equal(w.Students[s.Id].Skills, s.Skills);
                Assert.Equal(w.Students[s.Id].Talent, s.Talent);
                Assert.Equal(w.Students[s.Id].Cap, s.Cap);
            });
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void OriginsYieldDifferentIndividualsAndHiddenBirthStaysPrivate()
    {
        var students = Enumerable.Range(0, 8).SelectMany(seed => Simulation.Enroll(seed, "検証生", "その他").World.Students).ToArray();
        Assert.Equal(12, students.GroupBy(s => s.Profile.OriginId).Count());
        foreach (var group in students.GroupBy(s => s.Profile.OriginId))
        {
            Assert.True(group.Select(s => s.Skills[0]).Distinct().Count() > 1);
            Assert.True(group.Select(s => s.Talent[0]).Distinct().Count() > 1);
        }
        var sealedProfile = new LifeProfile { BirthId = "sealed" };
        Assert.Null(sealedProfile.Public().Birth);
        Assert.DoesNotContain("sealed", JsonSerializer.Serialize(sealedProfile.Public()));
        Assert.All(Catalog.Origins, origin =>
        {
            Assert.True(origin.Weight > 0);
            Assert.True(origin.Prologue.Distinct().Count() >= 3);
            Assert.All(origin.Prologue, id => Assert.True(Catalog.Childhood.ContainsKey(id)));
            Assert.All(origin.Skills.Keys, key => Assert.Contains(key, Catalog.Campus.Skills));
        });
        Assert.All(Catalog.Childhood.Values.SelectMany(s => s.Options), o => Assert.Contains(o.Skill, Catalog.Campus.Skills));
        Assert.Equal(7, Catalog.Births.Variants.Length);
    }
}
