using AcademyLife.Core;
using Raylib_cs;
using static AcademyLife.Client.Paper;
using Color = Raylib_cs.Color;

namespace AcademyLife.Client;

internal sealed partial class JournalApp
{
    static readonly Color Brick = new(144, 62, 53), Cream = new(255, 242, 204);

    void PageMark(string indicator, int y, Color color)
    {
        int width = indicator.Sum(c => c < 128 ? 9 : 17);
        ui.Text(indicator, 1210 - width, y, 17, color);
    }

    void SimplePage(StoryEvent story, StoryLine line, string[] rows, TextLayout layout, string mark)
    {
        Box(32, 103, 274, 444, Mint);
        Box(32, 103, 274, 8, Teal);
        Box(306, 103, 1, 444, Line);
        for (int i = 0; i < 8; i++)
        {
            int y = 138 + i * 53;
            Raylib.DrawCircle(291, y, 6, Teal);
            Raylib.DrawCircle(326, y, 6, Muted);
            Box(291, y - 2, 35, 5, Blue);
        }

        var c = story.Context;
        string date = PeriodLabel(c.Period);
        ui.Text(c.Phase == LifePhase.出生 ? "幼少期" : "学園生活", 65, 157, 21, Teal);
        ui.Text(date, 63, 212, Math.Clamp(199 / date.Length, 19, 39), Blue);
        Box(65, 272, 57, 4, Gold);
        // Pencil across the corner of the journal.
        Raylib.DrawLineEx(new(98, 464), new(222, 340), 24, Gold);
        Raylib.DrawLineEx(new(105, 469), new(229, 345), 6, Coral);
        Raylib.DrawLineEx(new(210, 352), new(219, 343), 25, Blue);
        Raylib.DrawTriangle(new(90, 455), new(76, 486), new(107, 472), Cream);
        Raylib.DrawTriangle(new(82, 473), new(76, 486), new(89, 480), Ink);
        Rule(62, 501, 201);

        ui.Text(Fit(line.Background, 20), 364, 148, 20, Teal);
        PageMark(mark, 148, Muted);
        string title = Fit(story.Title, 36);
        ui.Text(title, 362, 194, Math.Clamp(856 / Math.Max(1, title.Length), 23, 34), Blue);
        if (line.Speaker != "") ui.Text(Fit(SpeakerName(story, line), 26), 364, 242, 18, Teal);
        for (int i = 0; i < layout.Rows; i++)
        {
            int y = 276 + i * 44;
            if (rows.Length > i) ui.Text(rows[i], 364, y, layout.Size);
            Rule(364, y + 34, 855);
        }
    }

    void MatchPage(StoryEvent e, StoryMatch match, string mark)
    {
        string kind = match.IsMatch ? "模擬戦" : "実戦";
        Color theme = match.IsMatch ? Blue : Brick;
        Box(32, 103, 1216, 80, theme);
        Box(60, 122, 101, 42, Cream);
        ui.Text(kind, 60 + (101 - kind.Length * 21) / 2, 132, 21, theme);
        string title = e.Title.StartsWith(kind + "　") ? e.Title[(kind.Length + 1)..] : e.Title;
        ui.Text(Fit(title, 20), 186, 127, 30, White);
        ui.Text(PeriodLabel(e.Context.Period), 840, 135, 18, Cream);
        PageMark(mark, 135, White);

        void Roster(string[] names, string title, int x, Color color)
        {
            Box(x, 196, 562, 144, Line);
            Box(x + 1, 197, 560, 142, White);
            Box(x, 196, 562, 4, color);
            ui.Text(title, x + 18, 214, 20, color);
            ui.Text(names.Length + "人", x + 494, 214, 18, color);
            for (int i = 0; i < names.Length; i++)
            {
                int slot = x + 19 + i % 2 * 268, top = 256 + i / 2 * 42;
                bool self = names[i] == e.Context.Cast.GetValueOrDefault("player")?.Name;
                if (self) Box(slot - 4, top - 5, 258, 34, Mint);
                Raylib.DrawCircle(slot + 13, top + 11, 12, color);
                ui.Text((i + 1).ToString(), slot + 9, top + 3, 16, White);
                ui.Text(Fit(names[i], 11), slot + 34, top + 1, 19, self ? Teal : Ink);
            }
        }
        Roster(match.Allies, "味方　青組", 55, Teal);
        Roster(match.Rivals, "対戦相手　紅組", 663, Brick);
        Raylib.DrawCircle(640, 269, 19, Ink);
        ui.Text("VS", 630, 259, 20, White);

        void Detail(string caption, string text, int y, bool risk = false)
        {
            Color accent = risk ? Brick : Blue;
            Box(56, y, 133, 38, risk ? new(255, 230, 215) : Mint);
            ui.Text(caption, 71, y + 10, 18, accent);
            int size = Math.Clamp(1004 / Math.Max(text.Length, 1), 15, 20);
            ui.Text(text, 213, y + 9, size, risk ? Brick : Ink);
        }
        Detail(match.IsMatch ? "開催理由" : "発生理由", match.Reason, 357);
        Detail("参加目的", match.Purpose, 407);
        Detail("勝利条件", match.Rules, 457);
        Detail("負傷", match.Risk, 507, !match.IsMatch);
    }

    void BriefingPage(StoryEvent e, string[] rows, TextLayout layout, string mark)
    {
        Box(32, 103, 1216, 120, Brick);
        Raylib.DrawCircle(95, 162, 36, Cream);
        Box(91, 138, 8, 30, Brick);
        Raylib.DrawCircle(95, 180, 5, Brick);
        ui.Text(Fit(e.Title, 20), 155, 118, 31, White);
        ui.Text(PeriodLabel(e.Context.Period), 774, 126, 18, Cream);
        PageMark(mark, 126, White);
        for (int i = 0; i < rows.Length; i++) ui.Text(rows[i], 155, 163 + i * 25, layout.Size, White);
        var notes = e.Context.Notes;
        string[] sections = ["発端", "生徒会", "風紀委員会", "学園生活", "自分の立場", "周囲の立場"];
        int height = 320 / notes.Length;
        for (int i = 0; i < notes.Length; i++)
        {
            int y = 229 + i * height;
            if (i % 2 == 0) Box(46, y, 1188, height, Base);
            Color accent = i is 0 or 2 ? Brick : Teal;
            Box(63, y + 12, 4, height - 24, accent);
            string label = sections.ElementAtOrDefault(i) ?? "補足";
            ui.Text(label, 80, y + (height - 18) / 2, 18, accent);
            string note = notes[i].StartsWith(label + "（") ? notes[i][label.Length..] : notes[i];
            if (string.IsNullOrWhiteSpace(note)) note = "未確認";
            int size = Math.Clamp(1006 / note.Length, 17, 20);
            var parts = Paper.Wrap(note, 1006, size).ToArray();
            for (int j = 0; j < parts.Length; j++)
                ui.Text(parts[j], 206, y + (height - parts.Length * (size + 4)) / 2 + j * (size + 4), size, Ink);
        }
    }

    void MilestonePage(StoryEvent e, StoryLine line, string[] rows, TextLayout layout, string mark)
    {
        var c = e.Context;
        MilestonePicture(c, line);
        Box(609, 103, 5, 444, Gold);
        ui.Text(PeriodLabel(c.Period), 647, 135, 19, Teal);
        PageMark(mark, 136, Muted);
        string school = c.Values.GetValueOrDefault("school") ?? "";
        bool enrollment = (c.Id is "school.entry" or "school.decision") && school.Length > 0;
        string caption = enrollment ? e.Title : line.Speaker != "" ? SpeakerName(e, line) : line.Background;
        string title = Fit(enrollment ? school : e.Title, 30);
        int size = Math.Clamp(560 / Math.Max(1, title.Length), 24, 37);
        int y = 177;
        foreach (string row in Paper.Wrap(title, 560, size))
        {
            ui.Text(row, 646, y, size, Blue);
            y += size + 5;
        }
        Box(647, 248, 34, 3, Gold);
        ui.Text(Fit(caption, 25), 695, 239, 19, Teal);
        int first = enrollment && rows.FirstOrDefault() == school ? 1 : 0;
        y = 280;
        bool schedule = false;
        for (int i = first; i < rows.Length; i++)
        {
            if (!schedule && c.Id == "school.entry" && rows[i].Length > 0 &&
                c.Values.TryGetValue("schedule", out var notice) && notice.StartsWith(rows[i], StringComparison.Ordinal))
            {
                if (rows.Length - first < layout.Rows) y += 23;
                Box(635, y - 6, 594, 33 * (rows.Length - i) + 2, Mint);
                Box(635, y - 6, 4, 33 * (rows.Length - i) + 2, Teal);
                schedule = true;
            }
            ui.Text(rows[i], 647, y, layout.Size, schedule ? Blue : Ink);
            y += 33;
        }
    }

    // This is the only illustration slot used by the milestone layout. It takes its
    // palette and cast from the saved page, including when replayed from an album.
    void MilestonePicture(StoryContext c, StoryLine line)
    {
        bool ridgeway = c.Values.GetValueOrDefault("schoolId") == "1";
        switch (c.Id)
        {
            case "birth": Nursery(); break;
            case "school.decision":
            case "school.entry":
                SchoolGrounds(ridgeway);
                if (c.Id == "school.decision") Letter();
                break;
            case "char.buddy":
                SchoolGrounds(ridgeway);
                Box(33, 103, 576, 444, new(16, 41, 52, 103));
                if (c.Cast.TryGetValue("player", out var a) && c.Cast.TryGetValue("peer", out var b))
                {
                    void Badge(StoryActor person, int x)
                    {
                        bool speaks = c.Cast.GetValueOrDefault(line.Speaker)?.Id == person.Id;
                        Raylib.DrawCircle(x, 293, 71, speaks ? Gold : Teal);
                        Raylib.DrawCircle(x, 293, 66, White);
                        Portrait(person, x, 293, speaks ? line.Expression : "", "");
                        Box(x - 108, 389, 216, 45, speaks ? Cream : White);
                        ui.Text(Fit(person.Name, 10), x - 96, 402, 19, Blue);
                    }
                    Badge(a, 191);
                    Badge(b, 451);
                    Box(262, 290, 118, 5, Gold);
                    Spark(321, 293, 23, Cream);
                }
                break;
            case "school.org": Crest(ridgeway); break;
            case "graduation": Diploma(ridgeway); break;
            case "epilogue": SchoolGrounds(ridgeway, sunset: true); break;
            case "coup.outbreak": Announcement(); break;
            default: Power(c.Id == "growth.peak"); break;
        }
    }

    static void Spark(int x, int y, int r, Color color)
    {
        int d = r / 4;
        Raylib.DrawTriangle(new(x - d, y), new(x + d, y), new(x, y - r), color);
        Raylib.DrawTriangle(new(x + d, y), new(x - d, y), new(x, y + r), color);
        Raylib.DrawTriangle(new(x, y + d), new(x, y - d), new(x - r, y), color);
        Raylib.DrawTriangle(new(x, y - d), new(x, y + d), new(x + r, y), color);
    }

    static void NightSky(Color top, Color bottom)
    {
        Raylib.DrawRectangleGradientV(33, 103, 576, 444, top, bottom);
        for (int i = 0; i < 56; i++)
        {
            int x = 60 + i * 73 % 518, y = 128 + i * 113 % 378;
            if (i % 6 == 0) Spark(x, y, 6 + i % 11, Cream);
            else Raylib.DrawCircle(x, y, i % 2 + 1, White);
        }
    }

    static void Nursery()
    {
        NightSky(new(43, 61, 97), new(113, 167, 171));
        Raylib.DrawCircle(151, 201, 49, Cream);
        Raylib.DrawCircle(174, 189, 43, new Color(57, 82, 113, 255));
        for (int i = 0; i < 4; i++)
        {
            int x = 273 + i * 76, y = i % 2 == 0 ? 164 : 231;
            Box(x - 1, 103, 2, y - 103, White);
            Spark(x, y, 24, Gold);
        }
        // Wicker cradle, canopy, blanket and rockers.
        Color wicker = new(209, 137, 81), shade = new(132, 77, 58);
        Raylib.DrawEllipse(321, 502, 215, 17, new Color(17, 37, 60, 66));
        Raylib.DrawLineEx(new(263, 417), new(216, 485), 15, shade);
        Raylib.DrawLineEx(new(379, 417), new(426, 485), 15, shade);
        Raylib.DrawRing(new(321, 195), 301, 312, 56, 124, 60, shade);
        Raylib.DrawRing(new(276, 364), 0, 130, 180, 270, 36, Cream);
        Raylib.DrawRing(new(276, 364), 117, 130, 180, 270, 36, wicker);
        for (int i = 1; i <= 3; i++)
        {
            float angle = MathF.PI * (1 + i / 8f);
            Raylib.DrawLineEx(new(276, 364), new(276 + 120 * MathF.Cos(angle), 364 + 120 * MathF.Sin(angle)), 4, Gold);
        }
        Raylib.DrawEllipse(290, 354, 88, 33, White);
        Raylib.DrawEllipse(391, 359, 97, 44, Mint);
        Box(144, 365, 354, 54, wicker);
        Raylib.DrawCircle(188, 417, 44, wicker);
        Raylib.DrawCircle(454, 417, 44, wicker);
        Box(188, 416, 266, 45, wicker);
        for (int i = 0; i < 13; i++) Box(174 + i * 24, 388, 6, 47, shade);
        Box(135, 362, 372, 17, shade);
        Raylib.DrawCircle(321, 411, 29, Cream);
        Spark(321, 411, 20, Coral);
    }

    static void Power(bool peak)
    {
        NightSky(peak ? new(73, 58, 99) : Blue, peak ? new(163, 94, 106) : Teal);
        var light = peak ? Gold : Mint;
        Raylib.DrawCircle(321, 325, 174, new Color(240, 248, 255, 24));
        Raylib.DrawRing(new(321, 325), 151, 153, 0, 360, 120, light);
        for (int i = 0; i < 24; i++)
        {
            float angle = i * MathF.PI / 12;
            float x = MathF.Cos(angle), y = MathF.Sin(angle);
            int r = i % 3 == 0 ? 193 : 165;
            Raylib.DrawLineEx(new(321 + 159 * x, 325 + 159 * y), new(321 + r * x, 325 + r * y), i % 3 == 0 ? 4 : 2, light);
        }
        Raylib.DrawTriangle(new(237, 325), new(405, 325), new(321, 198), Cream);
        Raylib.DrawTriangle(new(405, 325), new(237, 325), new(321, 452), light);
        Raylib.DrawTriangle(new(321, 198), new(321, 452), new(405, 325), new Color(21, 67, 93, 80));
        Spark(321, 325, 56, White);
        if (peak)
            for (int i = -1; i <= 1; i++) Spark(321 + i * 55, 160 + Math.Abs(i) * 17, 23, Gold);
    }

    static void SchoolGrounds(bool ridgeway, bool sunset = false)
    {
        var sky = sunset ? new Color(119, 107, 159, 255) : ridgeway ? new(124, 164, 191) : new(113, 185, 209);
        var roof = ridgeway ? new Color(59, 72, 101, 255) : new(44, 95, 114);
        var stone = ridgeway ? new Color(176, 101, 74, 255) : new(250, 231, 187);
        var shade = ridgeway ? Brick : new(199, 152, 102);
        var green = ridgeway ? new Color(76, 116, 96, 255) : new(59, 127, 110);
        Raylib.DrawRectangleGradientV(33, 103, 576, 444, sky, sunset ? new(255, 168, 121) : Cream);
        int sunY = sunset ? 261 : 184;
        Raylib.DrawCircle(503, sunY, 56, new Color(255, 255, 225, 57));
        Raylib.DrawCircle(503, sunY, 40, Cream);
        for (int i = 0; i < 7; i++)
        {
            int x = 93 + i * 73, y = 153 + i * 43 % 105;
            Raylib.DrawEllipse(x, y, 42 + i % 4 * 5, 5, new Color(255, 255, 245, 130));
            Raylib.DrawEllipse(x + 14, y - 5, 18, 9, new Color(255, 255, 245, 125));
        }
        // Hillside and the far side of the campus.
        for (int i = 0; i < 12; i++)
        {
            int x = 33 + i * 48, h = ridgeway ? 113 + i * 37 % 87 : 58 + i * 7 % 31;
            Raylib.DrawTriangle(new(33, 404), new(609, 404), new(x, 430 - h), new Color(89, 138, 134, 92));
        }
        Box(33, 391, 576, 156, green);
        Box(78, 299, 486, 143, shade);
        Box(78, 305, 486, 129, stone);
        Box(68, 290, 506, 13, roof);
        Box(83, 265, 476, 27, roof);
        Raylib.DrawTriangle(new(66, 291), new(84, 291), new(84, 265), roof);
        Raylib.DrawTriangle(new(558, 291), new(577, 291), new(558, 265), roof);
        // Three storeys, including the recessed windows and stone sills.
        for (int floor = 0; floor < 3; floor++)
        {
            int y = 312 + floor * 42;
            Box(78, y + 30, 486, 4, shade);
            for (int i = 0; i < 14; i++)
            {
                int x = 90 + i * 34;
                Box(x, y, 20, 26, roof);
                Box(x + 2, y + 3, 16, 20, sunset || i % 5 == 3 ? Cream : sky);
                Box(x + 9, y, 2, 25, roof);
                Box(x, y + 10, 20, 2, roof);
                Box(x - 3, y + 25, 26, 4, White);
            }
        }
        Box(252, 255, 138, 187, shade);
        Box(262, 236, 118, 206, stone);
        // Distinct spire on the hill campus and tiled clock tower by the canal.
        Raylib.DrawTriangle(new(242, 243), new(400, 243), new(321, ridgeway ? 137 : 168), roof);
        Box(242, 240, 158, 8, roof);
        Box(320, 118, 3, 54, roof);
        Raylib.DrawTriangle(new(323, 118), new(323, 135), new(357, 128), Gold);
        Raylib.DrawCircle(321, 291, 35, roof);
        Raylib.DrawCircle(321, 291, 31, White);
        Raylib.DrawLineEx(new(321, 291), new(321, 268), 3, roof);
        Raylib.DrawLineEx(new(321, 291), new(334, 282), 4, roof);
        Raylib.DrawCircle(321, 291, 3, roof);
        Raylib.DrawCircle(321, 384, 39, roof);
        Box(282, 384, 78, 56, roof);
        Box(288, 384, 66, 54, shade);
        Box(320, 384, 3, 54, roof);
        Box(255, 334, 132, 10, White);
        foreach (int x in new[] { 261, 368 }) Box(x, 344, 13, 93, Cream);
        if (!ridgeway)
        {
            Raylib.DrawRectangleGradientV(33, 455, 576, 92, new(77, 154, 166), new(32, 107, 135));
            for (int i = 0; i < 31; i++)
                Box(39 + i * 43 % 500, 462 + i * 13 % 81, 21 + i * 11 % 49, 3, new(235, 246, 233, 150));
        }
        for (int i = 0; i < 11; i++)
        {
            int half = 74 + 6 * i, y = 437 + 10 * i;
            Box(321 - half, y, half * 2, 10, i % 2 == 0 ? stone : Cream);
            foreach (int side in new[] { -1, 1 }) Box(314 + half * side, y - 24, 14, 34, roof);
        }
        foreach (int side in new[] { -1, 1 })
        {
            Raylib.DrawLineEx(new(321 + 74 * side, 413), new(321 + 140 * side, 523), 7, Cream);
            for (int t = 0; t < 3; t++)
            {
                int x = 321 + side * (162 + 39 * t);
                int y = 385 + t * 15;
                Box(x - 6, y, 12, 64, shade);
                if (ridgeway)
                    for (int b = 0; b < 3; b++)
                        Raylib.DrawTriangle(new(x - 34, y + 35 - 29 * b), new(x + 34, y + 35 - 29 * b),
                            new(x, y - 44 - 29 * b), b % 2 == 0 ? Blue : green);
                else
                {
                    Raylib.DrawCircle(x, y + 15, 35, green);
                    Raylib.DrawCircle(x - 14, y - 1, 29, new Color(235, 158, 151, 255));
                    Raylib.DrawCircle(x + 9, y - 21, 27, new Color(255, 206, 188, 255));
                }
            }
        }
        if (sunset) Box(33, 103, 576, 444, new(180, 92, 120, 62));
    }

    static void Letter()
    {
        Box(69, 383, 198, 138, new(35, 45, 65, 88));
        Box(61, 374, 198, 138, Cream);
        Raylib.DrawTriangle(new(61, 374), new(160, 465), new(259, 374), White);
        Raylib.DrawCircle(160, 451, 22, Brick);
        Spark(160, 451, 13, Gold);
    }

    static void Crest(bool ridgeway)
    {
        var color = ridgeway ? Brick : Blue;
        NightSky(Ink, color);
        Raylib.DrawTriangle(new(179, 203), new(321, 490), new(463, 203), Gold);
        Box(179, 192, 284, 137, Gold);
        Raylib.DrawTriangle(new(179, 329), new(321, 490), new(463, 329), Gold);
        Box(193, 206, 256, 118, color);
        Raylib.DrawTriangle(new(193, 324), new(321, 469), new(449, 324), color);
        Box(224, 276, 194, 58, Cream);
        Raylib.DrawTriangle(new(224, 334), new(321, 354), new(418, 334), Cream);
        Box(318, 273, 6, 81, color);
        Spark(321, 245, 23, Gold);
        Spark(321, 392, 19, Gold);
    }

    static void Diploma(bool ridgeway)
    {
        NightSky(Blue, ridgeway ? new(134, 80, 98) : new(55, 139, 139));
        Raylib.DrawEllipse(321, 339, 107, 29, Ink);
        Box(214, 242, 214, 97, Ink);
        Raylib.DrawTriangle(new(121, 249), new(321, 321), new(521, 249), new Color(57, 79, 112, 255));
        Raylib.DrawTriangle(new(121, 249), new(521, 249), new(321, 174), new Color(57, 79, 112, 255));
        Raylib.DrawCircle(321, 249, 9, Gold);
        Raylib.DrawLineEx(new(321, 249), new(462, 279), 4, Gold);
        Box(460, 279, 4, 59, Gold);
        Raylib.DrawTriangle(new(450, 366), new(474, 366), new(462, 321), Gold);
        Box(174, 399, 294, 56, Cream);
        Raylib.DrawEllipse(175, 427, 15, 28, White);
        Raylib.DrawEllipse(468, 427, 15, 28, Gold);
        Raylib.DrawEllipse(468, 427, 9, 20, Cream);
        Box(305, 399, 32, 56, Brick);
        Raylib.DrawCircle(321, 432, 31, Coral);
        Spark(321, 432, 19, Gold);
    }

    static void Announcement()
    {
        NightSky(Brick, Ink);
        Box(177, 286, 155, 68, Mint);
        Box(212, 341, 43, 92, Teal);
        Box(168, 295, 27, 50, Gold);
        Raylib.DrawTriangle(new(204, 320), new(406, 416), new(406, 224), White);
        Raylib.DrawEllipse(406, 320, 22, 96, Gold);
        Raylib.DrawEllipse(408, 320, 16, 81, Coral);
        for (int i = -1; i <= 1; i++)
            Raylib.DrawLineEx(new(452, 320 + 31 * i), new(504, 320 + 69 * i), 7, Cream);
    }
}
