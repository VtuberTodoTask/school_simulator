using System.Numerics;
using System.Text;
using Raylib_cs;
using Font = Raylib_cs.Font;
using Color = Raylib_cs.Color;

namespace AcademyLife.Client;

internal sealed class Paper : IDisposable
{
    public static readonly Color Ink = new(32, 49, 57, 255), Blue = new(21, 72, 82, 255),
        Teal = new(0, 110, 103, 255), Mint = new(215, 236, 225, 255), Base = new(245, 243, 235, 255),
        White = new(255, 254, 249, 255), Line = new(204, 212, 202, 255), Muted = new(74, 96, 95, 255),
        Gold = new(224, 164, 75, 255);
    readonly string path = Path.Combine(AppContext.BaseDirectory, "assets", "BIZUDGothic-Regular.ttf");
    readonly SortedSet<int> glyphs = new(Enumerable.Range(32, 95));
    Font font;
    bool refresh = true;
    bool pressed;
    Vector2 mouse;

    public Paper()
    {
        if (!File.Exists(path)) throw new FileNotFoundException("日本語フォントを読み込めません。" + path);
        // Load the script before the first frame. A fast AUTO page can end before
        // a lazily discovered glyph reaches the next frame's texture.
        var data = Path.Combine(AppContext.BaseDirectory, "data");
        var scripts = Directory.EnumerateFiles(Path.Combine(data, "adv"), "*.json")
            .Concat(new[] { "campus", "campaign", "coup", "prologue", "skills", "supernatural" }
                .Select(name => Path.Combine(data, name + ".json")));
        foreach (string file in scripts)
            foreach (var rune in File.ReadAllText(file).EnumerateRunes())
                if (rune.Value >= 32) glyphs.Add(rune.Value);
    }

    public void Begin()
    {
        if (refresh)
        {
            if (font.Texture.Id != 0) Raylib.UnloadFont(font);
            font = Raylib.LoadFontEx(path, 32, glyphs.ToArray(), glyphs.Count);
            if (!Raylib.IsFontValid(font)) throw new InvalidDataException("日本語フォントが無効です。");
            Raylib.SetTextureFilter(font.Texture, TextureFilter.Bilinear);
            refresh = false;
        }
        float scale = Math.Min(Raylib.GetScreenWidth() / 1280f, Raylib.GetScreenHeight() / 720f);
        Vector2 offset = new((Raylib.GetScreenWidth() - 1280 * scale) / 2, (Raylib.GetScreenHeight() - 720 * scale) / 2);
        mouse = (Raylib.GetMousePosition() - offset) / scale;
        pressed = Raylib.IsMouseButtonReleased(MouseButton.Left);
        Raylib.BeginDrawing();
        Raylib.ClearBackground(Base);
        Raylib.BeginMode2D(new Camera2D { Offset = offset, Zoom = scale });
    }
    public static void End() { Raylib.EndMode2D(); Raylib.EndDrawing(); }
    public void Dispose() { if (font.Texture.Id != 0) Raylib.UnloadFont(font); }
    public void Text(string text, int x, int y, int size = 18, Color? color = null)
    {
        foreach (var rune in text.EnumerateRunes()) if (rune.Value >= 32 && glyphs.Add(rune.Value)) refresh = true;
        Raylib.DrawTextEx(font, text, new(x, y), size, 0, color ?? Ink);
    }
    public static void Box(int x, int y, int w, int h, Color color) => Raylib.DrawRectangle(x, y, w, h, color);
    public static void Rule(int x, int y, int width) => Box(x, y, width, 1, Line);
    public static void Panel(int x, int y, int w, int h)
    {
        Box(x, y, w, h, Line);
        Box(x + 1, y + 1, w - 2, h - 2, White);
    }
    public bool Button(string label, int x, int y, int w, int h = 40, bool primary = false, bool enabled = true)
    {
        bool over = mouse.X >= x && mouse.X < x + w && mouse.Y >= y && mouse.Y < y + h;
        Box(x, y, w, h, enabled ? primary ? Teal : Line : Line);
        if (!primary || !enabled) Box(x + 1, y + 1, w - 2, h - 2, over && enabled ? Mint : Base);
        if (over && primary && enabled) Box(x + 1, y + 1, w - 2, h - 2, Blue);
        Text(label, x + 10, y + (h - 17) / 2, 17, enabled && primary ? White : enabled ? Ink : Muted);
        if (over && enabled && pressed) { pressed = false; return true; }
        return false;
    }
    // BIZ UD Gothic uses half-width Latin and full-width Japanese.
    public static IEnumerable<string> Wrap(string value, int pixels, int size)
    {
        var line = new StringBuilder();
        int used = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            int width = rune.IsAscii ? (size + 1) / 2 : size;
            if (used + width > pixels || rune.Value == '\n')
            {
                yield return line.ToString();
                line.Clear();
                used = 0;
            }
            if (rune.Value == '\n') continue;
            line.Append(rune.ToString());
            used += width;
        }
        yield return line.ToString();
    }
    public void Lines(IEnumerable<string> entries, int x, int y, int width, int count, ref int scroll, int size = 17)
    {
        var lines = entries.SelectMany(v => Wrap(v, width - 24, size)).ToArray();
        int limit = Math.Max(0, lines.Length - count);
        if (mouse.X >= x && mouse.X < x + width && mouse.Y >= y && mouse.Y < y + count * (size + 9))
            scroll -= (int)(Raylib.GetMouseWheelMove() * 3);
        scroll = Math.Clamp(scroll, 0, limit);
        for (int i = 0; i < count && scroll + i < lines.Length; i++)
            Text(lines[scroll + i], x, y + i * (size + 9), size);
        if (limit == 0) return;
        int track = count * (size + 9) - 6, thumb = Math.Max(20, track * count / lines.Length);
        Box(x + width - 5, y, 3, track, Line);
        Box(x + width - 6, y + (track - thumb) * scroll / limit, 5, thumb, Teal);
    }
}
