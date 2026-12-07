using System.Text.Json;
using AcademyLife.Core;
using Raylib_cs;
using static AcademyLife.Client.Paper;

namespace AcademyLife.Client;

internal enum Pace { Manual, Auto, Fast, Skip }

internal sealed record PlaybackSettings(double WeekSeconds = 4, double FastWeekSeconds = 1,
    double CharactersPerSecond = 18, double FastCharactersPerSecond = 60,
    double MinimumSceneSeconds = 2, double FastMinimumSeconds = 0.6,
    double ResultSeconds = 2.5, double FastResultSeconds = 1)
{
    static string PathName => Path.Combine(Environment.GetEnvironmentVariable("ACADEMYLIFE_DATA_DIR") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AcademyLife"), "playback.json");
    public static PlaybackSettings Read()
    {
        if (!File.Exists(PathName)) return new();
        try { return JsonSerializer.Deserialize<PlaybackSettings>(File.ReadAllText(PathName), Catalog.Json) ?? new(); }
        catch (JsonException) { return new(); }
    }
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
        string temp = PathName + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temp, JsonSerializer.Serialize(this, Catalog.Json)); File.Move(temp, PathName, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    public double Seconds(Pace mode, Experience? scene)
    {
        if (mode == Pace.Skip) return 0;
        bool fast = mode == Pace.Fast;
        if (scene == null) return Math.Max(0.1, fast ? FastWeekSeconds : WeekSeconds);
        int chars = scene.Body.Length + scene.Dialogue.Length + scene.Past.Length + scene.Answer.Length + scene.Result.Length +
            scene.Changes.Sum(c => c.Describe().Length);
        double extra = scene.Result.Length > 0 || scene.Changes.Count > 0 ? (fast ? FastResultSeconds : ResultSeconds) : 0;
        return Math.Max(fast ? FastMinimumSeconds : MinimumSceneSeconds,
            chars / Math.Max(1, fast ? FastCharactersPerSecond : CharactersPerSecond)) + extra;
    }
}

// All deadlines use the monotonic Raylib clock. Choice, result and week are different contexts.
internal sealed class Playback
{
    public Pace Mode { get; private set; }
    public bool Paused { get; private set; }
    string? context;
    double duration, started, elapsed;
    public void Set(Pace mode) { Mode = mode; Paused = false; Reset(); }
    public void Reset() => context = null;
    public void Enter(string key, double seconds, double now)
    {
        if (context == key) return;
        context = key;
        duration = seconds;
        started = now;
        elapsed = 0;
    }
    double Passed(double now) => elapsed + (Paused ? 0 : Math.Max(0, now - started));
    public double Remaining(double now) => Math.Max(0, duration - Passed(now));
    public double Fraction(double now) => duration <= 0 ? 1 : Math.Clamp(Passed(now) / duration, 0, 1);
    public void Toggle(double now)
    {
        elapsed = Passed(now);
        started = now;
        Paused = !Paused;
    }
}

internal sealed partial class JournalApp
{
    readonly Playback clock = new();
    PlaybackSettings timings = PlaybackSettings.Read();
    static readonly string[] ModeNames = ["手動", "自動", "高速", "スキップ"];

    void Transport(string key, string target, Action advance, Experience? scene = null, string? blocked = null, double minimum = 0)
    {
        double now = Raylib.GetTime();
        clock.Enter(key + "|" + blocked, Math.Max(minimum,timings.Seconds(clock.Mode, scene)), now);
        bool timed = clock.Mode != Pace.Manual && !clock.Paused && blocked == null;
        string message = blocked ?? (clock.Paused ? $"一時停止中　残り {clock.Remaining(now):0.0} 秒" : clock.Mode == Pace.Manual ? "手動操作待ち" :
            $"{target}まで {clock.Remaining(now):0.0} 秒");
        Panel(24, 615, 1232, 65);
        ui.Text($"{ModeNames[(int)clock.Mode]}　{message}", 38, 625, 17, Blue);
        Box(39, 654, 300, 6, Line);
        Box(39, 654, (int)(300 * (blocked == null && clock.Mode != Pace.Manual ? clock.Fraction(now) : 0)), 6, Teal);
        for (int i = 0; i < 4; i++)
        {
            if (ui.Button(ModeNames[i], 355 + 94 * i, 627, 88, 39, clock.Mode == (Pace)i))
            { clock.Set((Pace)i); return; }
        }
        if (ui.Button(clock.Paused ? "再開" : "一時停止", 743, 627, 110, 39, enabled: clock.Mode != Pace.Manual))
        { clock.Toggle(now); return; }
        if (ui.Button("速度設定", 862, 627, 111, 39))
        { EditTiming(); clock.Reset(); return; }
        bool immediate = ui.Button("今すぐ進む", 1008, 627, 226, 39, true, blocked == null);
        if (immediate || timed && clock.Remaining(now) <= 0)
        {
            clock.Reset();
            advance();
        }
    }

    void EditTiming()
    {
        using var form = new Form { Text = "進行速度", ClientSize = new(390, 352),
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            StartPosition = FormStartPosition.CenterScreen, TopMost = true };
        string[] labels = ["通常週（秒）", "高速週（秒）", "通常の文字数／秒", "高速の文字数／秒",
            "通常イベントの最短秒数", "高速イベントの最短秒数", "結果を読む追加秒数", "高速時の結果追加秒数"];
        double[] values = [timings.WeekSeconds, timings.FastWeekSeconds, timings.CharactersPerSecond, timings.FastCharactersPerSecond,
            timings.MinimumSceneSeconds, timings.FastMinimumSeconds, timings.ResultSeconds, timings.FastResultSeconds];
        var inputs = new NumericUpDown[values.Length];
        for (int i = 0; i < inputs.Length; i++)
        {
            int y = 16 + i * 35;
            form.Controls.Add(new Label { Text = labels[i], Left = 18, Top = y + 4, Width = 235 });
            var input = new NumericUpDown { Left = 260, Top = y, Width = 104, DecimalPlaces = 1,
                Minimum = i is 2 or 3 ? 1 : i >= 6 ? 0 : 0.1m, Maximum = 1000, Increment = i is 2 or 3 ? 1 : 0.1m };
            input.Value = (decimal)Math.Clamp(values[i], (double)input.Minimum, (double)input.Maximum);
            form.Controls.Add(inputs[i] = input);
        }
        var ok = new System.Windows.Forms.Button { Text = "保存", Left = 260, Top = 304, Width = 104, DialogResult = DialogResult.OK };
        form.Controls.Add(ok); form.AcceptButton = ok;
        if (form.ShowDialog() != DialogResult.OK) return;
        var v = inputs.Select(input => (double)input.Value).ToArray();
        timings = new(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7]);
        timings.Save();
    }
}
