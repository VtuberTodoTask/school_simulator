using AcademyLife.Core;
using Raylib_cs;
using static AcademyLife.Client.Paper;
using Color = Raylib_cs.Color;

namespace AcademyLife.Client;

internal sealed partial class JournalApp
{
    // Training speed and story skipping are independent. In particular, skipping
    // weeks never grants permission to skip unread dialogue.
    enum StorySkip { Off, Seen, All }
    StorySkip storySkip;
    int overviewScroll, logScroll, incidentScroll, timelineScroll;
    bool showingLog, showingIncident;
    StoryEvent[]? storyHistory;
    int historyPage, replayIndex = -1, replayLine, replayPage;
    readonly Playback replayClock = new();
    const int HistoryRows = 6;

    void ResetReader()
    {
        storySkip = StorySkip.Off;
        storyHistory = null;
        showingLog = showingIncident = false;
        replayIndex = -1;
        overviewScroll = 0;
    }

    bool StoryControls()
    {
        if (IncidentButton()) return true;
        bool seen = storySkip == StorySkip.Seen, all = storySkip == StorySkip.All;
        if (ui.Button(seen ? "既読スキップ中" : "既読スキップ", 470, 22, 132, 40, seen))
            storySkip = seen ? StorySkip.Off : StorySkip.Seen;
        if (ui.Button(all ? "全文スキップ中" : "全文スキップ", 610, 22, 132, 40, all))
            storySkip = all ? StorySkip.Off : StorySkip.All;
        if (!ui.Button("イベント履歴", 750, 22, 144, 40, enabled: CS.StoryIndex > 0)) return false;
        OpenHistory(CS.Stories.Take(CS.StoryIndex));
        return true;
    }

    bool IncidentButton()
    {
        if (!course.IncidentNotes().Any()) return false;
        if (!ui.Button("事件メモ I", 355, 22, 107, 40) && !Raylib.IsKeyPressed(KeyboardKey.I)) return false;
        incidentScroll = timelineScroll = 0;
        showingIncident = true;
        return true;
    }

    bool CanSkipStory() => !clock.Paused && CS.CurrentStory is { } story &&
        (storySkip == StorySkip.All || storySkip == StorySkip.Seen && CS.ReadKeys.Contains(story.Scenes[CS.SceneIndex].ReadKey));

    void SkipStories()
    {
        // Consume the eligible prefix of the queue before drawing. This avoids
        // flashing a blank stage for every skipped event and saves only once.
        if (!CanSkipStory()) return;
        ChangeCourse(() =>
        {
            while (CanSkipStory())
                if (storySkip == StorySkip.All) course.SkipEvent();
                else course.SkipSeen();
        });
    }

    static string AnswerLabel(StoryContext c) =>
        c.Choices.FirstOrDefault(o => o.Id == c.Answer)?.Label ?? c.Answer;

    static StoryEvent ForReview(StoryEvent story)
    {
        var c = story.Context;
        if (string.IsNullOrEmpty(c.Answer)) return story;
        string text = "選んだ行動　" + AnswerLabel(c);
        if (!string.IsNullOrEmpty(c.Result)) text += "\n結果　" + c.Result;
        var record = new StoryLine("review", "", text, "回答の記録", story.Scenes[^1].Background, "", "");
        return story with { Scenes = [.. story.Scenes, record] };
    }

    void OpenHistory(IEnumerable<StoryEvent> completed)
    {
        storyHistory = completed.Reverse().Select(ForReview).ToArray();
        historyPage = 0;
        replayIndex = -1;
    }

    bool ReviewHeader(string title, string back)
    {
        Header(title);
        Box(896, 0, 384, 84, Blue);
        return ui.Button(back, 1014, 22, 230);
    }

    // Review uses its own cursor and clock. Neither the current campaign nor
    // the cross-playthrough read set is touched, even at the end of a replay.
    bool StoryOverlay()
    {
        if (showingIncident)
        {
            if (ReviewHeader("事件メモ", "元の画面へ") || Raylib.IsKeyPressed(KeyboardKey.I))
            {
                showingIncident = false;
                clock.Reset();
                return true;
            }
            string[] notes = course.IncidentNotes().ToArray();
            int divider = Array.IndexOf(notes, Campaign.IncidentHistoryHeading);
            ui.Text(PeriodLabel(CS.Period) + "　／　" + notes.FirstOrDefault(), 46, 109, 21, Teal);
            ui.Text("ホイールでスクロール　　I で閉じる", 912, 113, 17, Muted);
            Panel(32, 156, 592, 509);
            Panel(639, 156, 609, 509);
            Box(32, 156, 592, 54, Blue);
            Box(639, 156, 609, 54, Blue);
            ui.Text("分かっていること", 51, 172, 21, White);
            ui.Text(Campaign.IncidentHistoryHeading + "　／　新しい順", 658, 172, 21, White);
            if (Raylib.IsKeyPressed(KeyboardKey.PageDown)) timelineScroll += 15;
            if (Raylib.IsKeyPressed(KeyboardKey.PageUp)) timelineScroll -= 15;
            IEnumerable<string> facts = notes.Take(divider).Skip(1);
            if (divider <= 1) facts = ["新しい知らせが届くと、ここに記入されます。"];
            ui.Lines(facts, 51, 227, 558, 16, ref incidentScroll, 18);
            ui.Lines(notes.Skip(divider + 1).Reverse(), 658, 227, 575, 16, ref timelineScroll, 18);
            return true;
        }
        if (showingLog)
        {
            bool replay = storyHistory != null;
            var story = replay ? storyHistory![replayIndex] : CS.CurrentStory!;
            int index = replay ? replayLine : CS.SceneIndex;
            int page = replay ? replayPage : CS.PageIndex;
            if (ReviewHeader("バックログ　／　" + Fit(story.Title, 19), "本文に戻る"))
            {
                showingLog = false;
                (replay ? replayClock : clock).Reset();
                return true;
            }
            ui.Text($"{PeriodLabel(story.Context.Period)}　　表示中の場面まで　{index + 1} / {story.Scenes.Length}", 52, 111, 20, Teal);
            Panel(32, 155, 1216, 511);
            IEnumerable<string> Log()
            {
                for (int i = 0; i <= index; i++)
                {
                    var line = story.Scenes[i];
                    yield return $"―　{SpeakerName(story, line)}　／　{line.Background}";
                    var layout = Layout(story, i);
                    if (i == index)
                        foreach (string row in Dialogue(line, layout).Take((page + 1) * layout.Rows)) yield return row;
                    else yield return line.Text;
                    if (IsBriefing(story, i))
                        foreach (var note in story.Context.Notes) yield return note;
                    yield return "";
                }
            }
            ui.Lines(Log(), 58, 179, 1162, 16, ref logScroll, 20);
            return true;
        }
        if (storyHistory == null) return false;
        if (replayIndex >= 0)
        {
            ReadStory(storyHistory[replayIndex], replayLine, replayPage, replay: true);
            return true;
        }

        if (ReviewHeader("イベント履歴", "元の画面へ"))
        {
            storyHistory = null;
            clock.Reset();
            return true;
        }
        ui.Text("新しい順　／　選択や育成結果を変えずに読み返せます。", 40, 106, 19, Teal);
        int start = historyPage * HistoryRows;
        for (int i = start; i < Math.Min(start + HistoryRows, storyHistory.Length); i++)
        {
            int y = 147 + (i - start) * 76;
            var item = storyHistory[i];
            var c = item.Context;
            Panel(32, y, 1216, 70);
            Box(32, y, 5, 70, item.Importance >= 3 ? Gold : Teal);
            ui.Text(PeriodLabel(c.Period), 54, y + 11, 18, Blue);
            ui.Text(item.Category, 54, y + 39, 16, Muted);
            ui.Text(Fit(item.Title, 37), 273, y + 9, 21);
            string detail = string.IsNullOrEmpty(c.Answer) ? item.Summary : "選んだ行動　" + AnswerLabel(c);
            ui.Text(Fit(detail.ReplaceLineEndings(" "), 45), 274, y + 40, 16, Muted);
            if (ui.Button("読み返す", 1064, y + 14, 158, 42, true))
            {
                replayIndex = i;
                replayLine = replayPage = 0;
                replayClock.Set(Pace.Manual);
            }
        }
        if (ui.Button("前のページ", 32, 622, 154, 46, enabled: historyPage > 0)) historyPage--;
        if (ui.Button("次のページ", 196, 622, 154, 46, enabled: start + HistoryRows < storyHistory.Length)) historyPage++;
        ui.Text($"{historyPage + 1} / {(storyHistory.Length + HistoryRows - 1) / HistoryRows}　　全{storyHistory.Length}件", 378, 636, 18);
        return true;
    }

    static string SpeakerName(StoryEvent story, StoryLine line) =>
        story.Context.Cast.GetValueOrDefault(line.Speaker)?.Name ?? "地の文";

    readonly record struct TextLayout(int Width, int Size, int Rows);
    static bool IsBriefing(StoryEvent e, int index) =>
        e.Context.Id == "coup.outbreak" && index == 0 && e.Context.Notes.Length > 0;
    static TextLayout Layout(StoryEvent story, int index) => story.Format switch
    {
        StoryFormat.Simple => new(862, 24, 6),
        StoryFormat.Milestone when IsBriefing(story, index) => new(1056, 20, 2),
        StoryFormat.Milestone => new(552, 22, 8),
        // The whole roster and its four captions fit on one page. Keep the original
        // plain text with it so the log and the AUTO clock count all the names.
        StoryFormat.Match when story.Context.Match != null => new(1128, 20, int.MaxValue),
        _ => new(1128, 24, 4)
    };
    static IEnumerable<string> Dialogue(StoryLine line, TextLayout layout)
    {
        foreach (string paragraph in line.Text.ReplaceLineEndings("\n").Split('\n'))
        {
            // Leave room for a hanging stop, and keep opening quotation marks
            // with the next word. Never transfer a mark across an authored break.
            var rows = Paper.Wrap(paragraph, layout.Width, layout.Size).ToArray();
            for (int i = 1; i < rows.Length; i++)
            {
                string left = rows[i - 1], right = rows[i];
                if (right.Length > 0 && "、。！？）」』】…".Contains(right[0]))
                {
                    rows[i - 1] = left + right[0];
                    rows[i] = right[1..];
                }
                else if (left.Length > 0 && "（「『【".Contains(left[^1]))
                {
                    rows[i - 1] = left[..^1];
                    rows[i] = left[^1] + right;
                }
            }
            foreach (string row in rows)
                if (row.Length > 0 || paragraph.Length == 0) yield return row;
        }
    }

    void ReadStory(StoryEvent story, int index, int page, bool replay = false)
    {
        var line = story.Scenes[index];
        bool seen = !replay && CS.ReadKeys.Contains(line.ReadKey);
        string heading = story.Format switch
        {
            StoryFormat.Simple => "成長の記録",
            StoryFormat.Milestone => "人生の節目",
            StoryFormat.Match => "開始前の確認",
            _ => story.Category.Length > 5 ? story.Category : "物語　／　" + story.Category
        };
        if (replay)
        {
            if (ReviewHeader("再読　／　" + story.Category, "履歴へ戻る")) { replayIndex = -1; return; }
        }
        else if (CourseHeader(heading, stories: true)) return;
        var layout = Layout(story, index);
        var rows = Dialogue(line, layout).ToArray();
        int pages = 1 + (rows.Length - 1) / layout.Rows;
        page = Math.Clamp(page, 0, pages - 1);
        var visible = rows.Skip(page * layout.Rows).Take(layout.Rows).ToArray();
        bool last = index == story.Scenes.Length - 1 && page + 1 == pages;

        var timer = replay ? replayClock : clock;
        bool fast = timer.Mode == Pace.Fast;
        bool timed = timer.Mode is Pace.Auto or Pace.Fast;
        double now = Raylib.GetTime();
        int chars = visible.Sum(s => s.Length);
        if (IsBriefing(story, index)) chars += story.Context.Notes.Sum(s => s.Length);
        double seconds = Math.Max(fast ? timings.FastMinimumSeconds : timings.MinimumSceneSeconds,
            chars / Math.Max(1, fast ? timings.FastCharactersPerSecond : timings.CharactersPerSecond));
        if (story.Format == StoryFormat.Match) seconds = Math.Max(seconds, fast ? 1.2 : 4);
        if (last && !string.IsNullOrEmpty(story.Context.Result))
            seconds += fast ? timings.FastResultSeconds : timings.ResultSeconds;
        timer.Enter($"story/{index}/{page}", seconds, now);

        string indicator = replay ? "再読" : seen ? "既読" : "未読";
        if (pages > 1) indicator += $"　頁 {page + 1}/{pages}";
        if (story.Scenes.Length > 1) indicator += $"　　場面 {index + 1} / {story.Scenes.Length}";
        Panel(32, 103, 1216, 499);
        switch (story.Format)
        {
            case StoryFormat.Simple:
                SimplePage(story, line, visible, layout, indicator);
                break;
            case StoryFormat.Match when story.Context.Match is { } match:
                MatchPage(story, match, indicator);
                break;
            case StoryFormat.Milestone when IsBriefing(story, index):
                BriefingPage(story, visible, layout, indicator);
                break;
            case StoryFormat.Milestone:
                MilestonePage(story, line, visible, layout, indicator);
                break;
            default:
                StoryStage(story, line, index);
                Box(32, 357, 1216, 5, Gold);
                string speaker = Fit(SpeakerName(story, line), 18);
                ui.Text(speaker, 68, 382, 24, Teal);
                ui.Text(Fit(line.Expression, 12), 96 + speaker.Length * 24, 388, 17, Muted);
                ui.Text(indicator, 932, 386, 17, Muted);
                Rule(69, 423, 1140);
                for (int i = 0; i < visible.Length; i++)
                    ui.Text(visible[i], 69, 438 + i * 34, layout.Size);
                break;
        }
        string remaining = timer.Paused ? "一時停止中" : timed ? $"残り {timer.Remaining(now):0.0} 秒" : "手動で進む";
        ui.Text(remaining, 69, 571, 16, Teal);
        Box(211, 577, 995, 5, Line);
        double progress = timed ? timer.Fraction(now) : (index + (page + 1.0) / pages) / story.Scenes.Length;
        Box(211, 577, (int)(995 * progress), 5, Teal);

        if (ui.Button("バックログ", 32, 623, 219, 48))
        {
            logScroll = int.MaxValue / 2;
            showingLog = true;
            return;
        }
        if (ui.Button("手動", 260, 623, 84, 48, !timed)) { timer.Set(Pace.Manual); return; }
        if (ui.Button("AUTO", 352, 623, 93, 48, timer.Mode == Pace.Auto)) { timer.Set(Pace.Auto); return; }
        if (ui.Button("高速", 453, 623, 77, 48, fast)) { timer.Set(Pace.Fast); return; }
        if (ui.Button(timer.Paused ? "再開" : "一時停止", 538, 623, 112, 48, enabled: timed || timer.Paused))
        { timer.Toggle(now); return; }
        if (ui.Button("速度設定", 658, 623, 115, 48)) { EditTiming(); timer.Reset(); return; }
        if (ui.Button(replay ? "再読を終える" : "この話をスキップ", 781, 623, 216, 48))
        {
            if (replay) replayIndex = -1;
            else
            {
                ChangeCourse(() => course.SkipEvent());
                if (story.Context.Choices.Length == 0) status = story.Summary.ReplaceLineEndings("　");
            }
            return;
        }
        string next = last && replay ? "履歴へ戻る" : page + 1 < pages ? "次のページ" :
            last && story.Context.Match is { } start ? (start.IsMatch ? "模擬戦を始める" : "実戦を始める") :
            last && story.Context.Choices.Length > 0 ? "行動を選ぶ" : "次へ";
        if (!ui.Button(next, 1005, 623, 243, 48, true) && !Raylib.IsKeyPressed(KeyboardKey.Space) &&
            !Raylib.IsKeyPressed(KeyboardKey.Enter) && !(timed && !timer.Paused && timer.Remaining(now) <= 0)) return;
        if (!replay && CanSkipStory()) return;
        timer.Reset();
        if (replay)
        {
            if (last) replayIndex = -1;
            else if (page + 1 < pages) replayPage++;
            else { replayPage = 0; replayLine++; }
        }
        else if (page + 1 < pages) ChangeCourse(() => CS.PageIndex = page + 1);
        else ChangeCourse(() => course.NextLine(true));
    }

    void ChoiceDetail(string text, int x, int y, int width, Color color)
    {
        var rows = Paper.Wrap(text, width, 16).ToArray();
        for (int i = 0; i < Math.Min(rows.Length, 2); i++)
            ui.Text(rows[i], x, y + (rows.Length > 1 ? 4 : 15) + i * 22, 16, color);
    }

    static readonly Color[] PortraitColors =
    [
        new(46, 108, 112, 255), new(157, 88, 74, 255), new(80, 91, 137, 255),
        new(123, 91, 132, 255), new(81, 114, 68, 255), new(153, 106, 44, 255)
    ];

    void StoryStage(StoryEvent story, StoryLine line, int index)
    {
        string place = line.Background.Length == 0 ? story.Background : line.Background;
        bool night = place.IndexOfAny(['夜', '闇', '星']) >= 0;
        bool sunset = place.IndexOfAny(['夕', '暮', '茜']) >= 0 || place.Contains("放課後");
        bool morning = story.Context.Phase == LifePhase.出生;
        Color sky = night ? new(44, 60, 90, 255) : sunset ? new(162, 120, 132, 255) : new(112, 177, 185, 255);
        Color horizon = night ? new(133, 148, 166, 255) : sunset ? new(255, 210, 150, 255) : new(237, 241, 213, 255);
        Color wall = night ? new(47, 69, 92, 255) : sunset ? new(96, 88, 105, 255) : new(71, 117, 126, 255);
        Color light = night ? Gold : horizon;

        // An inset skyline behind the cast. Keep all geometry inside the paper
        // margins even at the smallest supported window size.
        Raylib.DrawRectangleGradientV(526, 103, 722, 254, sky, horizon);
        Raylib.DrawCircle(1142, sunset ? 204 : 163, 36, new Color(255, 248, 205, 72));
        Raylib.DrawCircle(1142, sunset ? 204 : 163, 26, new Color(255, 248, 205, 240));
        if (night) Raylib.DrawCircle(1152, 156, 23, sky);
        for (int i = 0; i < 12; i++)
        {
            int x = 534 + i * 58;
            int y = 125 + i * 41 % 81;
            Box(x, y, night ? 2 : 26 + i % 3 * 19, night ? 2 : 3, new(255, 254, 239, 93));
            int roof = 215 + i * 47 % 39;
            Box(x, roof, 57, 357 - roof, new(46, 83, 96, 66));
        }
        int tower = morning ? 816 : 913;
        Box(526, 255, 722, 102, wall);
        Box(526, 252, 722, 6, Blue);
        for (int i = 0; i < 28; i++) Box(539 + i * 25, 266, 15, 24, light);
        Box(tower - 41, 193, 82, 112, wall);
        Raylib.DrawTriangle(new(tower - 52, 194), new(tower + 52, 194), new(tower, 131), Blue);
        Box(tower - 49, 194, 98, 5, Blue);
        Box(tower - 1, 114, 2, 21, Blue);
        Raylib.DrawTriangle(new(tower, 114), new(tower, 126), new(tower + 23, 120), Gold);
        Raylib.DrawCircle(tower, 230, 25, Blue);
        Raylib.DrawCircle(tower, 230, 22, White);
        Raylib.DrawLineEx(new(tower, 230), new(tower, 214), 2, Blue);
        Raylib.DrawLineEx(new(tower, 230), new(tower + (morning ? -9 : 9), 236), 3, Blue);
        Raylib.DrawCircle(tower, 230, 3, Gold);
        for (int i = 0; i < 21; i++)
            Raylib.DrawCircle(550 + i * 33, 312 + i * 7 % 17, 23, Blue);
        Box(526, 318, 722, 39, Blue);
        if (place.IndexOfAny(['室', '寮', '廊', '窓', '館']) >= 0 || place.Contains("議場"))
        {
            Box(526, 103, 722, 9, Blue);
            for (int i = 1; i < 4; i++) Box(526 + i * 174, 103, 7, 219, Blue);
            Box(526, 158, 722, 5, Blue);
        }

        Box(32, 103, 494, 254, Ink);
        Box(64, 137, 36, 4, Gold);
        ui.Text(PeriodLabel(story.Context.Period), 116, 129, 19, Mint);
        string title = Fit(story.Title, 34);
        int split = title.IndexOf('　');
        int top = 177;
        if (title.Length > 12 && split is > 0 and <= 12 && title.Length - split <= 18)
        {
            ui.Text(title[..split], 63, top, 22, Gold);
            title = title[(split + 1)..];
            top += 36;
        }
        int size = Math.Clamp(428 / Math.Max(1, title.Length), 24, 33);
        foreach (string text in Paper.Wrap(title, 428, size))
        {
            ui.Text(text, 62, top, size, White);
            top += size + 8;
        }
        ui.Text(Fit(place, 22), 65, 294, 19, Mint);
        string seal = line.Effect;
        if (seal == "" && story.Category == "育成" && index == story.Scenes.Length - 1) seal = "成長";
        if (seal.Length > 0)
        {
            int width = 24 + Math.Min(7, seal.Length) * 17;
            Box(494 - width, 122, width, 34, Gold);
            ui.Text(Fit(seal, 7), 506 - width, 130, 17, Ink);
            Box(32, 103, 5, 254, Gold);
        }

        // Earlier releases saved a full player card even in childhood. Its
        // school affiliation and appearance are not part of a childhood record.
        if (story.Context.Phase == LifePhase.出生) return;
        var cast = story.Context.Cast;
        var speaker = cast.GetValueOrDefault(line.Speaker);
        var present = story.Scenes.Take(index + 1).Select(s => s.Speaker).Prepend("player")
            .Where(cast.ContainsKey).Select(role => cast[role]).DistinctBy(actor => actor.Id).ToList();
        if (speaker != null && present.IndexOf(speaker) >= 3) present[2] = speaker;
        int xCard = 887 - Math.Min(present.Count, 3) * 115 + 5;
        foreach (var actor in present.Take(3))
        {
            bool speaks = actor.Id == speaker?.Id;
            int y = speaks ? 267 : 276;
            Box(xCard, y + 3, 220, 66, new(17, 41, 47, 120));
            Box(xCard, y, 220, 66, speaks ? White : Mint);
            if (speaks) Box(xCard, y, 220, 5, Gold);
            Portrait(actor, xCard + 34, y + 34, speaks ? line.Expression : "", speaks ? line.Icon : "");
            ui.Text(Fit(actor.Name, 8), xCard + 65, y + 13, 18, speaks ? Teal : Ink);
            ui.Text(actor.Organization + "・" + actor.Appearance, xCard + 65, y + 39, 14, Muted);
            xCard += 230;
        }
    }

    void Portrait(StoryActor actor, int x, int y, string expression, string icon)
    {
        Color hair = PortraitColors[(int)((uint)actor.Id % PortraitColors.Length)];
        Raylib.DrawCircle(x, y, 23, hair);
        if (icon.Length is 1 or 2)
        {
            ui.Text(icon, x - 9 * icon.Length, y - 9, 18, White);
            return;
        }
        Raylib.DrawCircle(x, y + 2, 16, White);
        if (actor.Appearance is "長髪" or "編み髪")
            foreach (int side in new[] { -1, 1 })
                Raylib.DrawCircle(x + side * 17, y + 11, 6, hair);
        Raylib.DrawCircle(x - 7, y - 14, 10, hair);
        Raylib.DrawCircle(x + 8, y - 14, actor.Appearance == "横分け" ? 12 : 9, hair);
        if (actor.Appearance == "くせ毛")
            for (int i = -1; i <= 1; i++) Raylib.DrawCircle(x + i * 8, y - 10, 6, hair);
        if (actor.Appearance == "丸眼鏡")
        {
            Raylib.DrawCircleLines(x - 7, y + 3, 5, Ink);
            Raylib.DrawCircleLines(x + 7, y + 3, 5, Ink);
            Box(x - 2, y + 2, 4, 1, Ink);
        }
        bool smile = expression is "微笑" or "笑顔" or "安堵" or "得意げ" or "照れ";
        bool tense = expression is "真剣" or "苛立ち" or "緊張";
        bool worried = expression is "困惑" or "不安" or "心配" or "落胆" or "悲しみ" or "戸惑い";
        for (int side = -1; side <= 1; side += 2)
        {
            int eye = x + side * 7;
            if (smile) Raylib.DrawLine(eye - 2, y + 3, eye + 2, y + 3, Ink);
            else Raylib.DrawCircle(eye, y + 3, 2, Ink);
            if (tense || worried)
                Raylib.DrawLine(eye + side * 3, y - 3, eye - side * 3, y + (tense ? -1 : -5), Ink);
        }
        if (expression == "驚き") Raylib.DrawCircle(x, y + 10, 3, hair);
        else
        {
            int corner = y + (smile ? 8 : worried ? 12 : 10);
            Raylib.DrawLine(x - 4, corner, x, y + 10, hair);
            Raylib.DrawLine(x + 4, corner, x, y + 10, hair);
        }
    }
}
