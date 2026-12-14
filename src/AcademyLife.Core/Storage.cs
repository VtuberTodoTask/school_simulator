using System.Text.Json;

namespace AcademyLife.Core;

public sealed class Storage(string? root = null)
{
    readonly string directory = root ?? Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "AcademyLife");
    string SavePath => Path.Combine(directory, "current.json");
    public bool HasSave => File.Exists(SavePath);

    internal static void Write<T>(string path, T model)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = File.Create(tmp)) JsonSerializer.Serialize(file, model, Catalog.Json);
            // Windows readers can briefly prevent replacing an existing save.
            // Retry only the rename, never the game action or serialization.
            for (int attempt = 0; ; attempt++)
            {
                try { File.Move(tmp, path, true); break; }
                catch (Exception ex) when (OperatingSystem.IsWindows() && attempt < 4 &&
                    ex is IOException or UnauthorizedAccessException &&
                    (ex.HResult & 0xffff) is 5 or 32 or 33 && File.Exists(path))
                {
                    Thread.Sleep(10 << attempt);
                }
            }
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
    public void Save(WorldState w) => Write(SavePath, w);
    public Simulation Load()
    {
        using var file = File.OpenRead(SavePath);
        using var doc = JsonDocument.Parse(file);
        if (!doc.RootElement.TryGetProperty("schemaVersion", out var version) || version.GetInt32() is <1 or >6)
            throw new InvalidDataException("未対応のセーブ形式です。");
        var w = doc.Deserialize<WorldState>(Catalog.Json) ?? throw new InvalidDataException("セーブが空です。");
        if(version.GetInt32()<5)
            foreach(var student in w.Students)
            {
                var values=student.Policy.Values();
                student.Policy=WeeklyPolicy.For(Array.IndexOf(values,values.Max()));
            }
        if (w.Weeks is < 0 or > 156 || w.PlayerId < 0 || w.PlayerId >= w.Students.Count ||
            w.Students.Where((s, i) => s.Id != i || !s.Policy.Valid()).Any() ||
            !Catalog.Scenarios.Any(s => s.Id == w.Story.Id)) throw new InvalidDataException("セーブの内容が不正です。");
        if (version.GetInt32() < 3)
        {
            w.ChoiceStops = w.Pending == null ? 0 : 1;
            foreach (var entry in w.Diary.Entries)
                if (EventLibrary.All.TryGetValue(entry.Id, out var definition)) entry.Importance = definition.Importance;
        }
        if (version.GetInt32() == 1)
        {
            w.Diary.Random.State = unchecked((ulong)(long)w.Seed) ^ 0xe4a73c1567UL;
            w.Story.Stage = w.Definition.Nodes.Count(n => n.Week <= w.Weeks ||
                w.Story.History.Any(h => h.Week == n.Week));
        }
        if (w.Diary.ReadCount < 0 || w.Diary.ReadCount > w.Diary.Entries.Count ||
            (w.Diary.Awaiting is int i && (i < w.Diary.ReadCount || i >= w.Diary.Entries.Count)))
            throw new InvalidDataException("手帳の閲覧位置が不正です。");
        if (version.GetInt32() < 4)
        {
            static BattleRequest Legacy(BattleRequest b) => b with {
                Event = b.Match ? "交流試合" : "学園間戦闘", Reason = "両校の出場名簿に選ばれた。" };
            if (w.StagedBattle is { } staged) w.StagedBattle = Legacy(staged);
            for (int n=0; n<w.Battles.Count; n++)
                w.Battles[n] = w.Battles[n] with { Request = Legacy(w.Battles[n].Request) };
        }
        if (!Enum.IsDefined(w.BattleScreen) || w.BattleScreen == BattleScreen.Running &&
            (w.Phase != WeekPhase.Battle || w.StagedBattle == null || w.Pending != null) ||
            w.BattleScreen == BattleScreen.Result && (w.Phase != WeekPhase.Story ||
                w.Battles.LastOrDefault()?.Request.Week != w.Weeks + 1 || w.StagedBattle != null))
            throw new InvalidDataException("競技の保存位置が不正です。");
        if(!Enum.IsDefined(w.Admission) || w.Admission!=AdmissionPhase.Enrolled &&
            (w.Weeks!=0 || w.ProloguePlan.Length!=3 || w.ProloguePlan.Distinct().Count()!=3 ||
             w.ProloguePlan.Any(id=>!Catalog.Childhood.ContainsKey(id)) ||
             (w.Admission==AdmissionPhase.Prologue ? w.Player.Profile.Memories.Count>=3 : w.Player.Profile.Memories.Count!=3)))
            throw new InvalidDataException("入学前の保存位置が不正です。");
        // Versions 1–5 stored an individual cap array. The serializer ignores that retired field.
        w.SchemaVersion = 6;
        return new(w);
    }
    public void Archive(LifeRecord record)
    {
        if (string.IsNullOrEmpty(record.Key) || record.Key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_' && c != '-'))
            throw new InvalidDataException("卒業記録の識別子が不正です。");
        Write(Path.Combine(directory, "album", record.Key + ".json"), record);
    }
    public IEnumerable<LifeRecord> Album()
    {
        string album = Path.Combine(directory, "album");
        if (!Directory.Exists(album)) yield break;
        foreach (string path in Directory.GetFiles(album, "*.json").OrderByDescending(File.GetLastWriteTimeUtc))
        {
            using var file = File.OpenRead(path);
            yield return JsonSerializer.Deserialize<LifeRecord>(file, Catalog.Json) ?? throw new InvalidDataException(path);
        }
    }
}
