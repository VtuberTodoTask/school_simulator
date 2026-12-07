namespace AcademyLife.Core;

public sealed partial class Simulation
{
    static readonly int[][] ActivitySkills = [[0, 2, 3, 12], [1, 8, 9, 10, 11, 12, 13, 14, 15],
        [4, 5, 6], [2, 6, 7, 14, 15], [1, 3, 5]];
    static double Bound(double value) => Math.Clamp(value, 0, 100);
    static WeeklyLife Life => Rules.WeeklyLife;

    void CampusWeek(Student[] active)
    {
        foreach (var s in active)
        {
            if (s.Id != World.PlayerId) s.Policy = NpcPolicy(s);
            if (s.Recovery == 0)
            {
                var before = s.Id == World.PlayerId ? PublicSnapshot.Capture(World) : null;
                Grow(s, 0, Life.ClassGrowth);
                Measure(before, "必修授業");
            }
        }
        for (int slot = 0; slot < Life.FreePeriods; slot++)
        {
            foreach (var s in active) Activity(s);
            foreach (var group in active.GroupBy(s => (s.VisitingSchool, s.Facility)))
                MeetGroup(group, group.Key.Facility == 3 ? 0.92 : 0.32);
        }
        foreach (var group in active.Where(s => s.Organization != 0 && s.Recovery == 0)
                     .GroupBy(s => (s.School, s.Organization)))
            MeetGroup(group, 0.36);
        foreach (var s in active)
        {
            var before = s.Id == World.PlayerId ? PublicSnapshot.Capture(World) : null;
            s.Health = Bound(s.Health + (s.Fatigue < Life.HealthyFatigue ? Life.HealthRecovery : -Life.HealthLoss));
            s.Energy = Bound(100 - s.Fatigue * Life.EnergyCost);
            Measure(before, "週末の体調");
            OrganizationWeek(s, active);
        }
        World.SchoolRelations = (int)Bound(World.SchoolRelations + R.Index(5) - 2);
    }

    WeeklyPolicy NpcPolicy(Student s)
    {
        int[] weights = [2 + s.Curiosity / 22, 2 + s.Discipline / 25, 2 + s.Sociability / 20,
            1 + s.Ambition / 25 + (s.Organization > 0 ? 2 : 0), 2 + (int)(s.Fatigue / 12)];
        weights[s.Goal] += 5;
        if(s.Recovery>0 || s.Health<Life.ForcedRestHealth) return WeeklyPolicy.For(4);
        weights[4]+=(int)((100-s.Health)/10);
        for(int i=0;i<weights.Length;i++)
            weights[i]+=s.Profile.Affinity(i)*3+(int)(ActivitySkills[i].Average(k=>s.Talent[k])*5);
        return WeeklyPolicy.For(R.Weighted(weights));
    }

    void Activity(Student s)
    {
        var before = s.Id == World.PlayerId ? PublicSnapshot.Capture(World) : null;
        int[] weights=s.Policy.Values();
        // Ordinary activities stay available even at the extremes of either value axis.
        weights[2]=Math.Max(1,weights[2]+s.Profile.Good/25);
        weights[3]=Math.Max(1,weights[3]+s.Profile.Order/25);
        int action = s.Recovery > 0 || s.Fatigue > Life.ForcedRestFatigue || s.Health < Life.ForcedRestHealth
            ? 4 : R.Weighted(weights);
        s.VisitingSchool = s.School;
        s.Facility = action switch
        {
            0 => R.Index(2), 1 => 2, 2 => 3, 3 => 4,
            _ => s.Recovery > 0 || s.Health < Life.ClinicHealth ? 6 : 5
        };
        if (action == 2 && (World.Weeks + 1) % 8 == 0 && R.Chance(0.5)) s.VisitingSchool = 1 - s.School;
        Grow(s, R.Pick(ActivitySkills[action]), (action == 4 ? Life.RestGrowth : 1) * s.Policy.GrowthMultiplier(action));
        s.Fatigue = Bound(s.Fatigue + (action == 4 ? -Life.RestRelief : action == 1 ? Life.TrainingFatigue : Life.OtherFatigue));
        s.Happiness = Bound(s.Happiness + (action is 2 or 4 ? Life.HappinessGain : -Life.HappinessLoss));
        if (s.Facility == 6) s.Health = Bound(s.Health + Life.ClinicRecovery);
        if (action == 3) s.Service++;
        Measure(before, Campus.Activities[action]+(action==s.Policy.Focus ? "（重点）" : ""));
    }

    void Grow(Student s, int index, double amount)
    {
        double room = (s.Cap[index] - s.Skills[index]) / s.Cap[index];
        s.Skills[index] += Math.Min(s.Cap[index] - s.Skills[index],
            amount * Rules.Growth * s.Talent[index] * Math.Max(0, 1 - s.Fatigue / Life.FatigueDivisor) * room);
    }

    void MeetGroup(IEnumerable<Student> members, double chance)
    {
        var pool = members.ToArray();
        for (int i = pool.Length - 1; i > 0; i--)
        {
            int j = R.Index(i + 1);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }
        for (int i = 1; i < pool.Length; i += 2)
            if (R.Chance(chance)) Contact(pool[i - 1], pool[i], World.Weeks + 1);
    }

    void Contact(Student a, Student b, int week)
    {
        var ab = World.Link(a.Id, b.Id);
        var ba = World.Link(b.Id, a.Id);
        bool observed = a.Id == World.PlayerId || b.Id == World.PlayerId;
        string peer = a.Id == World.PlayerId ? b.Name : a.Name;
        Student other = a.Id == World.PlayerId ? b : a;
        var before = observed && week > 0 ? PublicSnapshot.Capture(World, other.Id) : null;
        ChangeFeelings(a, b, ab, week);
        ChangeFeelings(b, a, ba, week);
        var feelings = before == null ? null : Measure(before, "交流", other.Id);
        if (observed && ab.Meetings == 1 && week > 0) Observe("meeting", other, changes: feelings);
        if (observed && ab.Meetings == 1 && week > 0) World.SocialLog($"{peer}と初めて言葉を交わした。");
        if (a.Partner == b.Id && R.Chance(Rules.BreakupChance * (1 + ab.Dislike / 30)))
        {
            var prior = observed ? PublicSnapshot.Capture(World) : null;
            a.Partner = b.Partner = null;
            if (observed) Observe("parting", other, changes: Measure(prior, "交際の終了"));
            if (observed) World.SocialLog($"{peer}と話し合い、交際を終えた。");
        }
        else if (a.Partner == null && b.Partner == null && ab.Love >= Rules.DatingThreshold &&
                 ba.Love >= Rules.DatingThreshold && R.Chance((ab.Love + ba.Trust) / 140))
        {
            var prior = observed ? PublicSnapshot.Capture(World) : null;
            a.Partner = b.Id;
            b.Partner = a.Id;
            a.EverDated = b.EverDated = true;
            if (observed) Observe("together", other, changes: Measure(prior, "交際の開始"));
            if (observed) World.SocialLog($"{peer}と気持ちが通じ、交際を始めた。");
        }
        if (a.Organization == 0 && a.School == b.School && b.Organization != 0 &&
            R.Chance((a.Policy.Organization + ab.Trust / 12 + OrganizationFit(a,b.Organization)) / 150)) Join(a, b.Organization);
        else if (b.Organization == 0 && b.School == a.School && a.Organization != 0 &&
            R.Chance((b.Policy.Organization + ba.Trust / 12 + OrganizationFit(b,a.Organization)) / 150)) Join(b, a.Organization);
    }

    void ChangeFeelings(Student from, Student to, Relationship link, int week)
    {
        double affinity = 1 - Math.Abs(from.Curiosity - to.Curiosity) / 150.0;
        affinity += .10 - (Math.Abs(from.Profile.Good-to.Profile.Good)+Math.Abs(from.Profile.Order-to.Profile.Order))/1000.0;
        bool good = R.Chance(0.32 + 0.35 * affinity + from.Sociability / 450.0 + link.Trust / 700);
        if (good) link.Trust = Bound(link.Trust + 1 + 5 * R.Unit());
        bool affection = R.Chance(from.RomanticInterest * affinity + link.Trust / 220);
        if (affection)
            link.Love = Bound(link.Love + 1 + 6 * R.Unit());
        if ((!Rules.ExclusiveEmotions || !(good || affection)) && R.Chance(0.16 + link.Hostility / 350))
        {
            link.Hostility = Bound(link.Hostility + R.Unit() * 3);
            link.Dislike = Bound(link.Dislike + R.Unit() * 4);
        }
        link.Meetings++;
        link.LastWeek = week;
        from.Contacts++;
    }

    void Join(Student s, int kind)
    {
        var before = s.Id == World.PlayerId ? PublicSnapshot.Capture(World) : null;
        s.Organization = kind;
        s.Rank = 0;
        s.Service = 0;
        World.MembershipHistory.Add(new(World.Weeks + 1, s.Id, kind, 0));
        if (s.Id == World.PlayerId && World.InitialConditions.Length > 0)
            Observe(kind == 0 ? "resign" : "join", changes: Measure(before, kind == 0 ? "脱退" : "入会"));
        if (s.Id == World.PlayerId) World.Log(kind == 0 ? "所属組織を離れた。" : $"{Campus.Organizations[kind]}に加入した。");
    }

    void OrganizationWeek(Student s, Student[] active)
    {
        if (s.Organization == 0)
        {
            if (R.Chance(s.Policy.Organization / 85.0)) Join(s, 1 + R.Index(4));
            return;
        }
        World.Organizations[s.School * Campus.Organizations.Length + s.Organization].Activity += s.Policy.Organization;
        if (s.Policy.Focus != 3 && R.Chance(0.012)) { Join(s, 0); return; }
        if (s.Rank >= 3 || s.Service < 5 + s.Rank * 12) return;
        int next = s.Rank + 1;
        int capacity = next == 3 ? 1 : next == 2 ? 2 : 30;
        if (active.Count(t => t.School == s.School && t.Organization == s.Organization && t.Rank == next) < capacity &&
            R.Chance((s.Policy.Organization + s.Skills[7] / 18 + s.Fame / 25 + OrganizationFit(s,s.Organization)) / 85))
        {
            var before = s.Id == World.PlayerId ? PublicSnapshot.Capture(World) : null;
            s.Rank = next;
            s.Profile.Shift(1,0);
            World.MembershipHistory.Add(new(World.Weeks + 1, s.Id, s.Organization, next));
            if (s.Id == World.PlayerId) Observe("promotion", changes: Measure(before, "昇進"));
            if (s.Id == World.PlayerId) World.Log($"{Campus.Organizations[s.Organization]}の{Campus.Ranks[next]}に昇進した。");
        }
    }

    static double OrganizationFit(Student s,int kind)
    {
        int activity=kind switch { 1=>2,2=>3,3=>1,_=>0 };
        return s.Profile.Affinity(activity) + s.Profile.Order/100.0 + ActivitySkills[activity].Average(i=>s.Talent[i]);
    }
}
