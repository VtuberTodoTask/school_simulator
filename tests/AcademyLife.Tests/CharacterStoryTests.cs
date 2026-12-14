using AcademyLife.Core;
using Xunit;

namespace AcademyLife.Tests;

public class CharacterStoryTests
{
    [Theory]
    [InlineData(1, 0, "observe", "char.friend")]
    [InlineData(2, 1, "field", "char.visit")]
    [InlineData(1, 4, "accord", "char.signal")]
    [InlineData(2, 0, "observe", "char.rematch")]
    [InlineData(18, 0, "observe", "char.mutual")]
    public void ConversationsKeepTheirCastAndReferToRealExperiences(int seed, int focus, string route, string expected)
    {
        var game = Campaign.Birth(seed, "検証生", "その他", route == "field", [Coup.Definition.Id]);
        game.SetFocus(focus);
        var intervention = Coup.Definition.Routes.Single(r => r.Id == route);
        for (int step = 0; step < 120 && game.State.Phase != LifePhase.エピローグ; step++)
        {
            while (game.State.CurrentStory != null) game.SkipEvent();
            if (game.State.ChildhoodChoice != null) game.Recall(0);
            else if (game.World.StagedBattle != null) game.FinishBattle();
            else if (game.State.Deciding) game.Intervene(game.Available(intervention) ? route : "observe");
            else game.Advance();
        }
        Assert.Equal(LifePhase.エピローグ, game.State.Phase);
        var stories = game.State.Stories.Select(e => e.Context).Where(c => c.Id.StartsWith("char.")).ToArray();
        Assert.Contains(stories, c => c.Id == expected);
        int player = game.Player.Id;
        foreach (var story in stories)
        {
            int peer = story.Cast["peer"].Id;
            Assert.NotEqual(player, peer);
            Assert.Equal(peer, story.Peer);
            if (StoryBook.Default[story.Id].Requires is string prior)
                Assert.Contains(stories, c => c.Period < story.Period && c.Id == prior && c.Peer == peer);
            if (story.Id is "char.buddy" or "char.signal") Assert.Equal(game.State.Buddy, peer);
            if (story.Id == "char.invite")
                Assert.Contains(game.State.Moments, m => m.Period == story.Period && m.Kind == "放課後の誘い" &&
                    m.From == player && m.To == peer);
            if (story.Id is "char.love" or "char.mutual")
            {
                Assert.Contains(story.Bonds, b => b.From == player && b.To == peer && b.Love > 0);
                if (story.Id == "char.mutual")
                    Assert.Contains(story.Bonds, b => b.From == peer && b.To == player && b.Love > 0);
            }

            if (story.Id is not ("char.field" or "char.visit" or "char.signal" or "char.match" or "char.replay" or
                "char.rival" or "char.rematch" or "char.aid" or "char.comfort")) continue;
            // A mock match and a defence can occur in the same school period.
            bool match = story.Id is not ("char.field" or "char.visit");
            var battle = Assert.Single(game.World.Battles, b => b.Request.Week + game.State.Childhood == story.Period &&
                b.Request.Match == match);
            int team = story.Id is "char.rival" or "char.rematch" ? 1 : 0;
            Assert.Contains(peer, battle.Request.Teams[team]);
            if (story.Id == "char.comfort") Assert.Equal(1, battle.Winner);
            if (story.Id == "char.aid")
                Assert.Contains(battle.Assists, a => a.From == peer && a.To == player && a.Amount > 0);
            if (story.Id == "char.visit")
                Assert.Contains(battle.Performances, p => p.Student == player && p.Recovery > 0);
        }
    }
}
