using System.Text.Json;
using System.Text.Json.Nodes;
using AcademyLife.Core;
using Xunit;

namespace AcademyLife.Tests;

public class FeedbackTests
{
    [Fact]
    public void WeeklyTotalsReconcileWithTheWorldAndEveryRecordedTransaction()
    {
        var game = Simulation.Enroll(51, "検証生", "その他");
        var w = game.World;
        while (w.Record == null)
        {
            var opening = PublicSnapshot.Capture(w, all: true);
            game.AdvanceWeek();
            while (w.Pending != null) game.Answer(0);
            var report = w.Reports[^1];
            Assert.Equal(w.Weeks, report.Week);
            Assert.Equal(w.Diary.Entries.Count(e => e.Week == w.Weeks), report.EventCount);
            var actual = opening.Compare(PublicSnapshot.Capture(w, all: true), w, "");
            Assert.Equal(actual, report.Totals.Select(c => c with { Cause = "" }));
            foreach (var change in report.Totals)
            {
                var steps = report.Transactions.Where(t => t.Field == change.Field && t.Peer == change.Peer).ToArray();
                Assert.NotEmpty(steps);
                Assert.Equal(change.Before, steps[0].Before);
                Assert.Equal(change.After, steps[^1].After);
                for (int i = 1; i < steps.Length; i++) Assert.Equal(steps[i - 1].After, steps[i].Before);
            }
            foreach (var e in w.Diary.Entries.Where(e => e.Week == w.Weeks))
                Assert.All(e.Changes, c => Assert.Contains(c, report.Transactions));
        }
        Assert.Contains(w.Reports, r => r.EventCount == 0 && r.Totals.Count > 0);
        Assert.All(w.Diary.Entries.Where(e => e.Id is "score-win" or "score-loss"),
            e => Assert.Contains(e.Changes, c => c.Field == "認知度"));
    }

    [Fact]
    public void AnswerRecordsActualGrowthNearTheCapAndReadingPreservesIt()
    {
        var game = Simulation.Enroll(43, "検証生", "その他");
        var w = game.World;
        while (w.Pending?.Kind != "life" || w.Diary.Entries[w.Diary.Awaiting!.Value].Id != "chalk")
        {
            Assert.Null(w.Record);
            if (w.Pending != null) game.Answer(0);
            else game.AdvanceWeek();
        }
        w.Diary.OmitReadings(true);
        var scene = w.Diary.Unread!;
        const int skill = 7;
        var p = w.Player;
        p.Skills[skill] = WeeklyGrowth.Maximum - 0.1;
        double before = p.Skills[skill];
        game.Answer(1);
        var change = Assert.Single(scene.Changes, c => c.Field == Catalog.Campus.Skills[skill]);
        Assert.Equal(before, change.Before);
        var report = w.CurrentReport ?? w.Reports[^1];
        Assert.Contains(change, report.Transactions);
        Assert.Equal(change.After - before, change.Delta);
        Assert.InRange(change.Delta!.Value, double.Epsilon, 0.1);
        Assert.Equal(scene.Answer, change.Cause);
        double afterAllEvents = p.Skills[skill];
        w.Diary.MarkRead();
        Assert.Equal(afterAllEvents, p.Skills[skill]);
    }

    [Fact]
    public void OldSaveResumesPendingChoiceAndStartsMeasuringAtNextFullWeek()
    {
        var game = Simulation.Enroll(43, "検証生", "その他");
        var w = game.World;
        while (w.Pending?.Kind != "life" || w.Phase != WeekPhase.Events)
        {
            Assert.Null(w.Record);
            if (w.Pending != null) game.Answer(0);
            else game.AdvanceWeek();
        }
        var legacy = JsonSerializer.SerializeToNode(w, Catalog.Json)!.AsObject();
        legacy["schemaVersion"] = 2;
        legacy["phase"] = (int)WeekPhase.Finish;
        foreach (var key in new[] { "reports", "currentReport", "remainingEvents", "choiceStops" }) legacy.Remove(key);
        var diary = legacy["diary"]!.AsObject();
        foreach (var key in new[] { "dedicatedScreens", "lastOpenedEntry", "lastOpenedChoice" }) diary.Remove(key);
        foreach (var entry in diary["entries"]!.AsArray()) entry!.AsObject().Remove("changes");
        var dir = Directory.CreateTempSubdirectory("academy-v2-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "current.json"), legacy.ToJsonString());
            var loaded = new Storage(dir.FullName).Load();
            var next = loaded.World;
            var current = next.Diary.Entries[next.Diary.Awaiting!.Value];
            Assert.Equal(w.Diary.Entries[w.Diary.Awaiting!.Value].Id, current.Id);
            int count = next.Diary.Entries.Count;
            loaded.Answer(0);
            Assert.NotEmpty(current.Answer);
            Assert.Equal(count, next.Diary.Entries.Count);
            Assert.Equal(w.Weeks + 1, next.Weeks);
            loaded.AdvanceWeek();
            while (next.Pending != null) loaded.Answer(0);
            Assert.Equal(next.Weeks, Assert.Single(next.Reports).Week);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void ReadingAndSkippingProduceTheSameDiaryAndReport()
    {
        static WorldState Play(bool skip)
        {
            var game = Simulation.Enroll(51, "検証生", "その他");
            var w = game.World;
            var d = w.Diary;
            while (true)
            {
                d.OmitReadings(skip);
                if (d.Unread != null)
                {
                    d.OpenForwardEntry();
                    int screens = d.DedicatedScreens;
                    d.OpenForwardEntry();
                    Assert.Equal(screens, d.DedicatedScreens);
                    if (d.ReadCount == d.Awaiting) game.Answer(0);
                    else d.MarkRead();
                }
                else if (w.Pending != null)
                {
                    d.OpenSeparateChoice(w.ChoiceStops);
                    game.Answer(0);
                }
                else if (w.Record != null) return w;
                else game.AdvanceWeek();
            }
        }
        var read = Play(false);
        var skipped = Play(true);
        Assert.True(read.Diary.DedicatedScreens > skipped.Diary.DedicatedScreens);
        Assert.Equal(read.ChoiceStops, skipped.ChoiceStops);
        Assert.Equal(read.Record!.Key, skipped.Record!.Key);
        Assert.Equal(JsonSerializer.Serialize(read.Reports), JsonSerializer.Serialize(skipped.Reports));
        Assert.Equal(read.Random.State, skipped.Random.State);
        Assert.Equal(read.Diary.Random.State, skipped.Diary.Random.State);
    }
}
