namespace AcademyLife.Core;

public sealed partial class Simulation
{
    public WorldState World { get; }
    readonly IBattleResolver resolver;
    RandomStream R => World.Random;
    static Campus Campus => Catalog.Campus;
    static Rules Rules => Catalog.Rules;

    public Simulation(WorldState world, IBattleResolver? battleResolver = null)
    {
        World = world;
        resolver = battleResolver ?? new ArenaResolver();
    }

    public static Simulation Enroll(int seed, string name, string gender, IReadOnlyList<int>? childhoodAnswers = null)
    {
        var game=BeginEnrollment(seed,name,gender);
        var answers=childhoodAnswers ?? new[]{0,0,0};
        if(answers.Count!=3) throw new ArgumentException("プロローグの回答は3件です。");
        foreach(int answer in answers) game.AnswerChildhood(answer);
        game.OpenSchool();
        return game;
    }

    public static Simulation BeginEnrollment(int seed, string name, string gender)
    {
        if (string.IsNullOrWhiteSpace(name) || !Campus.Genders.Contains(gender))
            throw new ArgumentException("名前・性別を確認してください。");
        var rng = new RandomStream { State = unchecked((ulong)(long)seed) };
        var scenario = Catalog.Scenarios[rng.Weighted(Catalog.Scenarios.Select(s => s.Weight).ToArray())];
        var w = new WorldState { Seed = seed, Random = rng, Story = new() { Id = scenario.Id } };
        var game = new Simulation(w);
        int school = rng.Index(2);
        for (int a = 0; a < Campus.Academies.Length; a++)
        {
            for (int k = 0; k < Campus.Organizations.Length; k++) w.Organizations.Add(new() { School = a, Kind = k });
            for (int grade = 1; grade <= 3; grade++) game.AddClass(a, grade);
        }
        var p = rng.Pick(w.Active.Where(s => s.School == school && s.Grade == 1).ToArray());
        w.PlayerId = p.Id;
        p.Name = name.Trim();
        p.Gender = gender;
        foreach(var npc in w.Students.Where(s=>s.Id!=p.Id)) game.NpcChildhood(npc);
        w.ProloguePlan=game.ChildhoodPlan(p);
        w.Admission=AdmissionPhase.Prologue;
        return game;
    }

    void FinishEnrollment()
    {
        var w=World;
        var p=w.Player;
        w.InitialSkills = [.. p.Skills];
        var entryState = PublicSnapshot.Capture(w, all: true);
        foreach (var s in w.Students)
        {
            var peer = R.Pick(w.Students.Where(t => t.Id != s.Id && s.School == t.School && s.Grade == t.Grade).ToArray());
            Contact(s, peer, 0);
        }
        InitialCandidates();
        w.InitialConditions = $"{Campus.Appearances[p.Appearance]}・{Campus.Origins[p.Origin]}・{Campus.Organizations[p.Organization]}";
        w.Journal.Add(new(0, $"{Campus.Academies[p.School].Name}に入学した。"));
        w.Diary.Random.State = unchecked((ulong)(long)w.Seed) ^ 0xe4a73c1567UL;
        var acquaintance = w.Relations.Values.First(r => r.From == p.Id);
        var firstContact = entryState.Compare(PublicSnapshot.Capture(w, all: true), w, "入学時の顔合わせ")
            .Where(c => c.Peer == acquaintance.To).ToList();
        Observe("door", w.Students[acquaintance.To], 0, changes: firstContact);
    }

    internal void AddClass(int school, int grade)
    {
        var names = Campus.Academies[school];
        for (int i = 0; i < 10; i++)
        {
            var s = new Student
            {
                Id = World.Students.Count, Name = R.Pick(names.Family) + " " + R.Pick(names.Given),
                Gender = R.Pick(Campus.Genders), Grade = grade, School = school, VisitingSchool = school,
                Appearance = R.Index(Campus.Appearances.Length), Origin = R.Index(Campus.Origins.Length),
                Curiosity = R.Index(101), Sociability = R.Index(101), Discipline = R.Index(101),
                Ambition = R.Index(101), Goal = R.Index(5), RomanticInterest = R.Unit(),
                Organization = R.Chance(0.5) ? 0 : 1 + R.Index(4)
            };
            s.Rank = s.Organization == 0 ? 0 : Math.Min(grade - 1, 1);
            GenerateBackground(s);
            if (World.Weeks>0) NpcChildhood(s);
            World.Students.Add(s);
        }
    }

    public void SetPolicy(WeeklyPolicy policy)
    {
        if (!policy.Valid()) throw new ArgumentException("重点活動を一つ選んでください。");
        if (World.Admission != AdmissionPhase.Enrolled || World.Phase != WeekPhase.Start || World.Record != null) throw new InvalidOperationException("週の開始時に変更できます。");
        World.Player.Policy = policy;
    }

    public void AdvanceWeek()
    {
        var w = World;
        if (w.Admission != AdmissionPhase.Enrolled || w.Pending != null || w.Record != null || w.BattleScreen != BattleScreen.None) return;
        if (w.Phase == WeekPhase.Start)
        {
            w.CurrentReport = new() { Week = Now, Opening = PublicSnapshot.Capture(w, all: true) };
            var active = w.Active.ToArray();
            CampusWeek(active);
            AfterBattleLife();
            w.StagedBattle = MakeBattle(active);
            w.Phase = WeekPhase.Battle;
            if (w.StagedBattle?.Teams.Any(team => team.Contains(w.PlayerId)) == true)
            {
                AwaitChoice("strategy", w.StagedBattle.Match ? "交流試合に出場します。個人方針を選んでください。" : "自治学園の競技区で戦闘が発生。個人方針を選んでください。", Enum.GetNames<Strategy>());
                return;
            }
        }
        if (w.Phase == WeekPhase.Battle)
        {
            if (w.StagedBattle != null) ApplyBattle(resolver.Resolve(w,w.StagedBattle));
            w.StagedBattle = null;
            w.Phase = WeekPhase.Story;
        }
        if (w.Phase == WeekPhase.Story)
        {
            ProcessStory();
            if (w.Pending != null) return;
            w.Phase = WeekPhase.Events;
        }
        if (w.Phase == WeekPhase.Events)
        {
            WeeklyEvents();
            if (w.Pending != null) return;
            w.Phase = WeekPhase.Finish;
        }
        if (w.Phase == WeekPhase.Finish) FinishWeek();
    }

    void AwaitChoice(string kind, string prompt, string[] options)
    {
        World.Pending = new(kind, prompt, options);
        World.ChoiceStops++;
    }

    public void Answer(int option, bool watchBattle = false)
    {
        var w = World;
        var choice = w.Pending ?? throw new InvalidOperationException("回答待ちのイベントがありません。");
        if ((uint)option >= choice.Options.Length) throw new ArgumentOutOfRangeException(nameof(option));
        w.Pending = null;
        if (choice.Kind == "strategy")
        {
            w.LastStrategy = (Strategy)option;
            w.StagedBattle = w.StagedBattle! with { Personal = w.LastStrategy };
            if (w.StagedBattle.Captains.Contains(w.PlayerId))
            {
                AwaitChoice("command", "指揮官として部隊に示す方針を選んでください。", Enum.GetNames<Strategy>());
                return;
            }
        }
        else if (choice.Kind == "command")
        {
            w.LastCommand = (Strategy)option;
            w.StagedBattle = w.StagedBattle! with { Command = w.LastCommand };
        }
        else if (choice.Kind == "life")
        {
            var scene = Diary.Entries[Diary.Awaiting!.Value];
            ResolveOption(scene, EventLibrary.All[scene.Id].Options![option]);
            Diary.Awaiting = null;
        }
        else
        {
            CompleteNode(option == 0, choice.Options[option]);
            w.Phase = WeekPhase.Events;
        }
        if (watchBattle && choice.Kind is ("command" or "strategy") && resolver.Start(w,w.StagedBattle!) is { } arena)
        {
            watching = arena;
            w.BattleScreen = BattleScreen.Running;
            return;
        }
        AdvanceWeek();
    }

    void FinishWeek()
    {
        var w = World;
        var latestBattle = w.Battles.LastOrDefault();
        foreach (var s in w.Active.Where(s => s.Recovery > 0))
        {
            bool justInjured = latestBattle?.Request.Week == w.Weeks + 1 &&
                latestBattle.Performances.Any(p => p.Student == s.Id && p.Recovery > 0);
            if (!justInjured)
            {
                var before = s.Id == w.PlayerId ? PublicSnapshot.Capture(w) : null;
                s.Recovery--;
                Measure(before, "保健室での回復");
            }
        }
        if ((w.Weeks + 1) % 13 == 0)
            w.Log($"今期の記録　交流 {w.Player.Contacts}回／競技勝利 {w.Player.Wins}回。");
        CloseReport();
        w.Weeks++;
        w.Phase = WeekPhase.Start;
        if (w.Weeks % 52 != 0) return;
        foreach (var s in w.Active.ToArray())
        {
            if (s.Grade == 3) s.Graduated = true;
            else s.Grade++;
        }
        if (w.Weeks == 156)
        {
            w.Journal.Add(new(w.Weeks, "卒業証書を受け取った。"));
            w.Record = CreateRecord();
            return;
        }
        for (int school = 0; school < Campus.Academies.Length; school++) AddClass(school, 1);
        RefreshRoles();
        w.Journal.Add(new(w.Weeks, $"{w.Player.Grade}年生に進級。両校に新入生が入学した。"));
    }

    LifeRecord CreateRecord()
    {
        var w = World;
        var p = w.Player;
        var friends = w.Relations.Values.Where(x => x.From == p.Id && x.Trust >= 25)
            .OrderByDescending(x => x.Trust).Take(4).Select(x => w.Students[x.To].Name);
        string role = w.Story.Hero == p.Id ? "主人公" : w.Story.Friend == p.Id ? "友人" : "モブ";
        var identity = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { p.Name, p.Gender, Background=p.Profile.Public(), Diary.Entries }, Catalog.Json);
        string signature = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(identity))[..16];
        return new($"{w.Seed}_{p.Id}_{w.Random.State:x16}_{signature}", w.Seed, p.Name, Campus.Academies[p.School].Name,
            w.Weeks, role, Campus.Organizations[p.Organization], p.Organization == 0 ? "役職なし" : Campus.Ranks[p.Rank],
            string.Join("、", friends), p.Partner is int id ? w.Students[id].Name : "なし",
            w.Definition.Name, w.Story.Ending, w.InitialSkills, [.. p.Skills], [.. w.Journal], w.InitialConditions, [.. w.Story.Roles],
            AlbumMemories(Diary.Entries), p.Profile.Public());
    }
}
