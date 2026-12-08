using System.Globalization;

namespace FM26SimpleEditor;

public sealed record StaffSearchProfile(string Key, IReadOnlyDictionary<string, int> Weights, string? CategoryKey = null)
{
    public string Label => Key == "__all" ? L10n.Get("RecruitAnyJob") : CategoryKey is null ? L10n.Get("StaffJob_" + Key) : L10n.Get("CoachingCategory_" + CategoryKey);
    public override string ToString() => Label;
}
public enum StaffInterest { Likely, Borderline, Uncertain, Unlikely }
public sealed record StaffInterestEstimate(StaffInterest Band, int Score, IReadOnlyList<string> Reasons, bool NoClearUpgrade = false)
{
    public string Label => L10n.Get(Band == StaffInterest.Borderline && Score <= -10 ? "RecruitInterest_BorderlineRisk" :
        Band == StaffInterest.Borderline && NoClearUpgrade ? "RecruitInterest_Lateral" : "RecruitInterest_" + Band);
}
public sealed record StaffCandidate(StaffRow Person, StaffSearchProfile Profile, double? Quality,
    StaffInterestEstimate Interest, CoachingRating? BestTraining)
{
    public string Name => Person.Name;
    public uint Uid => Person.Uid;
    public uint? PublicId => Person.Id;
    public string Club => Person.NoClubRecord ? L10n.Get(Person.FreeAgentInferred ? "RecruitFreeAgentInferred" : "RecruitNoClubRecord") : Person.ClubName;
    public int? ClubReputation => Person.ClubReputation is >= 1 and <= 10000 ? Person.ClubReputation : null;
    public string CurrentRole => Person.RoleDisplay;
    public string Team => Person.TeamDisplay;
    public int? Ca => Person.Ca;
    public int? Pa => Person.Pa;
    public int? CurrentReputation => Person.CurrentReputation;
    public int? TargetJobCode { get; init; }
    public int? JobPreference => StaffRecruitment.JobPreference(Person, Profile, TargetJobCode);
    public int? Age => Person.Age;
    public int? YouthWork => StaffRecruitment.Attribute(Person, "working_with_youngsters");
    public long? Wage => Person.Wage;
    public double? CurrentRoleStars => Person.CurrentRoleStars;
    public double? RoleStars => StaffRecruitment.Stars(Person, Profile);
    public double? TrainingStars => BestTraining?.Stars;
    public string TrainingCategory => BestTraining is null ? "—" : L10n.Get("CoachingCategory_" + BestTraining.Category.Key);
    public string InterestLabel => Interest.Label;
    public string MainAttributes => string.Join(" · ", Profile.Weights.OrderByDescending(w => w.Value).Select(w =>
        L10n.Get("StaffAttribute_" + w.Key) + ": " + (StaffRecruitment.Attribute(Person, w.Key)?.ToString(L10n.Culture) ?? "—")));
}

// Transparent shortlist heuristics. No official FM acceptance or job-rating formula is claimed.
public static class StaffRecruitment
{
    public static StaffSearchProfile AllRoles { get; } = new("__all", new Dictionary<string, int>());
    private static StaffSearchProfile Role(string key, params (string Key, int Weight)[] fields) => new(key, fields.ToDictionary(f => f.Key, f => f.Weight));
    public static IReadOnlyList<StaffSearchProfile> Roles { get; } = Array.AsReadOnly<StaffSearchProfile>([
        Role("manager", ("tactical_knowledge",3), ("man_management",3), ("judging_ability",2), ("motivating",2)),
        Role("assistant_manager", ("judging_ability",3), ("tactical_knowledge",3), ("man_management",2), ("motivating",2)),
        Role("coach", ("coaching",3), ("determination",2), ("discipline",2), ("motivating",2)),
        Role("goalkeeping_coach", ("coaching_goalkeeping",6), ("determination",2), ("discipline",2), ("motivating",2)),
        Role("fitness_coach", ("coaching_fitness",6), ("determination",2), ("discipline",2), ("motivating",2)),
        Role("set_piece_coach", ("coaching_set_pieces",6), ("coaching_tactical",3), ("determination",2), ("discipline",2), ("motivating",2)),
        Role("head_youth_development", ("working_with_youngsters",4), ("judging_potential",3), ("judging_ability",2), ("man_management",1)),
        Role("head_player_development", ("working_with_youngsters",3), ("judging_potential",3), ("man_management",2), ("judging_ability",2)),
        Role("director_of_football", ("negotiating",4), ("judging_ability",3), ("judging_potential",3)),
        Role("technical_director", ("judging_staff_ability",4), ("negotiating",3), ("man_management",3)),
        Role("scout", ("judging_ability",4), ("judging_potential",4), ("adaptability",2)),
        Role("chief_scout", ("judging_ability",3), ("judging_potential",3), ("man_management",2), ("adaptability",2)),
        Role("analyst", ("analysing_data",6), ("tactical_knowledge",3), ("judging_ability",1)),
        Role("physio", ("physiotherapy",8), ("man_management",2)),
        Role("head_physio", ("physiotherapy",6), ("man_management",4)),
        Role("sports_scientist", ("sports_science",8), ("analysing_data",2)),
        Role("head_sports_science", ("sports_science",6), ("man_management",3), ("analysing_data",1)),
        // No verified doctor-rating input: expose known doctors without fabricated quality stars.
        Role("doctor")
    ]);
    public static IReadOnlyList<StaffSearchProfile> Training { get; } = CoachingStars.Categories.Select(c => new StaffSearchProfile(c.Key, c.Weights, c.Key)).ToArray();
    public static int? AnalystJob(StaffRow person) => !person.IsHumanManager && person.JobKey == "analyst" && person.JobCode is int code && code is >= 0 and <= 255 && (code & 254) is 58 or 60 or 62 ? code & 254 : null;
    public static bool CanAssessCurrent(StaffRow person) => person.JobKey == "analyst" ? AnalystJob(person).HasValue : !person.JobFamilyOnly;
    public static IReadOnlyList<StaffSearchProfile> CurrentProfiles(StaffRow person)
    {
        if (person.IsHumanManager || !person.JobCode.HasValue || !CanAssessCurrent(person)) return [];
        var job = Roles.SingleOrDefault(p => p.Key == person.JobKey);
        return job is null ? [] : new[] { job }.Concat(Training.Where(p => DesiredJob(p) == person.JobKey)).ToArray();
    }
    public static StaffSearchProfile? CurrentProfile(StaffRow person)
    {
        var profiles = CurrentProfiles(person);
        // Only categories belonging to the decoded job: a physio's coaching talent
        // must not inflate their rating, nor an outfield coach's goalkeeping talent.
        return profiles.Where(p => p.CategoryKey is not null).OrderByDescending(p => Quality(person, p))
            .FirstOrDefault() ?? profiles.FirstOrDefault();
    }
    public static double? Stars(StaffRow person, StaffSearchProfile profile)
    {
        if (profile.CategoryKey is string key) return CoachingStars.Calculate(person).Single(c => c.Category.Key == key).Stars;
        return Quality(person, profile) is double q ? Math.Clamp(Math.Round(q / 4 * 2, MidpointRounding.AwayFromZero) / 2, .5, 5) : null;
    }
    public static double? CurrentStars(StaffRow person) => CurrentProfile(person) is StaffSearchProfile profile ? Stars(person, profile) : null;
    public static string CurrentStarsTooltip(StaffRow person) =>
        (CurrentProfile(person) is StaffSearchProfile profile ? profile.Label + "\n" : "") + L10n.Get("StaffCurrentRoleStarsNote") + (AnalystJob(person).HasValue && person.JobFamilyOnly ? "\n" + L10n.Get("AnalystCategoryNote") : "");
    public static int? Attribute(StaffRow person, string key) => person.Attributes.TryGetValue(key, out int n) && n is >= 1 and <= 20 ? n : null;
    public static double? Quality(StaffRow person, StaffSearchProfile profile)
    {
        if (person.IsHumanManager || profile.Weights.Count == 0) return null;
        if (profile.CategoryKey is string key) return CoachingStars.Calculate(person).Single(c => c.Category.Key == key).Score / 15.0;
        if (profile.Weights.Keys.Any(k => Attribute(person, k) is null)) return null;
        return profile.Weights.Sum(w => Attribute(person, w.Key)!.Value * w.Value) / (double)profile.Weights.Values.Sum();
    }
    public static string DesiredJob(StaffSearchProfile profile) => profile.CategoryKey switch
    {
        null => profile.Key, "Goalkeeping" => "goalkeeping_coach", "Fitness" => "fitness_coach", "SetPieces" => "set_piece_coach", _ => "coach"
    };
    public static string JobPreferenceKey(StaffSearchProfile profile, int? analystCode = null) =>
        profile.Key == "analyst" && analystCode == 62 ? "head_performance_analyst" : DesiredJob(profile);
    public static int? JobPreference(StaffRow person, StaffSearchProfile profile, int? analystCode = null) =>
        person.JobPreferences.TryGetValue(JobPreferenceKey(profile, analystCode), out int value) && value is >= 0 and <= 20 ? value : null;
    private static DateTime? Date(string? value) => DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    private static bool Reputation(int? value) => value is >= 1 and <= 10000;
    public static StaffInterestEstimate Estimate(StaffRow person, StaffSearchProfile profile, StaffRecruitmentResult destination, long offeredWage = 0, int? targetJobCode = null)
    {
        var reasons = new List<string>(); int score = 0;
        var clock = Date(destination.GameDate); var end = Date(person.ContractEnd); var start = Date(person.ContractStart);
        bool expired = person.HasContract && clock.HasValue && end.HasValue && end < clock;
        bool current = person.HasContract && !expired && (!start.HasValue || !clock.HasValue || start <= clock);
        bool repKnown = current && Reputation(person.ClubReputation) && Reputation(destination.ClubReputation);
        if (repKnown)
        {
            int delta = destination.ClubReputation!.Value - person.ClubReputation!.Value;
            score += (int)Math.Round(delta * .006);
            reasons.Add(L10n.Format("RecruitRepComparison", destination.ClubReputation, person.ClubReputation));
            if (person.Personality.TryGetValue("ambition", out int ambition) && ambition is >= 1 and <= 20 && Math.Abs(delta) >= 1000)
            { score += Math.Sign(delta) * (ambition - 1) / 4; reasons.Add(L10n.Format("RecruitAmbition", ambition)); }
        }
        else reasons.Add(L10n.Get("RecruitRepUnknown"));
        if (new[] { "home", "current", "world" }.All(k => person.Reputation.TryGetValue(k, out int value) && value is >= 1 and <= 10000))
            reasons.Add(L10n.Format("RecruitPersonalReputation", person.Reputation.GetValueOrDefault("home"), person.CurrentReputation, person.Reputation.GetValueOrDefault("world")));
        else reasons.Add(L10n.Get("RecruitPersonalReputationMissing"));
        if (AnalystJob(person) is int analystCode)
            reasons.Add(L10n.Format("AnalystVariantContext", analystCode) + (person.JobFamilyOnly ? " " + L10n.Get("AnalystCategoryNote") : ""));
        if (JobPreference(person, profile, targetJobCode) is int preference)
            reasons.Add(L10n.Format("RecruitJobPreference", L10n.Get("StaffJob_" + JobPreferenceKey(profile, targetJobCode)), preference));
        if (expired) { score += 12; reasons.Add(L10n.Get("RecruitExpired")); }
        else if (current && end.HasValue && clock.HasValue && end.Value <= clock.Value.AddMonths(6))
        { score += 8; reasons.Add(L10n.Get("RecruitExpiring")); }
        if (!person.HasContract) reasons.Add(L10n.Get("RecruitContractUnknown"));
        if (start > clock) reasons.Add(L10n.Get("RecruitFutureContract"));
        if (current && person.Personality.TryGetValue("loyalty", out int loyalty) && loyalty is >= 1 and <= 20)
        { score -= (loyalty - 1) / 4; reasons.Add(L10n.Format("RecruitLoyalty", loyalty)); }
        if (offeredWage > 0 && current && person.Wage is > 0)
        {
            double ratio = offeredWage / (double)person.Wage;
            score += ratio < .75 ? -30 : ratio < 1 ? -12 : ratio >= 1.5 ? 15 : ratio >= 1.1 ? 6 : 0;
            reasons.Add(L10n.Format("RecruitWageComparison", offeredWage, person.Wage));
        }
        else reasons.Add(L10n.Get("RecruitWageUnknown"));
        // Current employer country is a relocation proxy, not nationality or proof of residence.
        bool international = current && person.ClubNationId.HasValue && destination.ClubNationId.HasValue && person.ClubNationId != destination.ClubNationId;
        if (international)
        {
            reasons.Add(L10n.Get("RecruitRelocationUnknown"));
            if (Attribute(person, "adaptability") is int adapt && adapt <= 5)
            { score -= 5; reasons.Add(L10n.Get("RecruitAdaptability")); }
        }
        bool differentRole = profile.CategoryKey is null && person.JobKey != profile.Key;
        if (differentRole || person.JobKey is null || person.JobFamilyOnly)
            reasons.Add(L10n.Get("RecruitRoleUnknown"));
        if (person.JobKey == "manager" && profile.Key != "manager")
        { score -= 15; reasons.Add(L10n.Get("RecruitManagerChange")); }
        if (person.EmploymentCount > 1) reasons.Add(L10n.Get("RecruitMultipleJobs"));
        if (repKnown && destination.ClubReputation!.Value <= person.ClubReputation!.Value - 1500 && offeredWage == 0)
            reasons.Add(L10n.Get("RecruitPrestigeRisk"));
        // A small club-reputation gain is not evidence of a career improvement.
        // The 10% margin is a conservative tool rule, not an FM acceptance threshold.
        bool noClearUpgrade = repKnown && destination.ClubReputation!.Value < person.ClubReputation!.Value * 1.10;
        if (noClearUpgrade) reasons.Add(L10n.Get("RecruitNoClearUpgrade"));
        score = Math.Clamp(score, -100, 100);
        StaffInterest band = !repKnown && !expired ? StaffInterest.Uncertain : score >= 10 ? StaffInterest.Likely : score >= -20 ? StaffInterest.Borderline : StaffInterest.Unlikely;
        if (noClearUpgrade && band == StaffInterest.Likely) band = StaffInterest.Borderline;
        // Active contracts at a more prestigious club are conservatively excluded.
        // Expiry and a hypothetical pay rise cannot establish willingness to talk.
        bool prestigeDrop = repKnown && destination.ClubReputation!.Value < person.ClubReputation!.Value;
        if (prestigeDrop)
        {
            score = Math.Min(score, -21);
            band = StaffInterest.Unlikely;
            reasons.Add(L10n.Get("RecruitPrestigeBarrier"));
        }
        // Conservative screening rule, not a decoded FM negotiation cooldown.
        // Do not let prestige, salary or imminent expiry cancel a recent signature.
        if (current && clock.HasValue && start.HasValue && start.Value > clock.Value.AddMonths(-3))
        {
            score = Math.Min(score, -21);
            band = StaffInterest.Unlikely;
            reasons.Add(L10n.Get("RecruitRecentSignature"));
        }
        if (person.NoClubRecord)
        {
            reasons.Add(L10n.Get(person.FreeAgentInferred ? "RecruitFreeAgentEvidence" : "RecruitNoClubEvidence"));
            band = StaffInterest.Uncertain;
        }
        if ((person.NoClubRecord && person.PossibleBoardReference) || person.JobKey == "chairperson" || person.JobKey == "director")
        {
            reasons.Add(L10n.Get("RecruitPossibleBoardReference"));
            score = Math.Min(score, -21);
            band = StaffInterest.Unlikely;
        }
        if (Date(person.RetirementDate) is DateTime retirement)
        {
            reasons.Add(L10n.Format("RecruitRetirement", retirement.ToString("dd/MM/yyyy")));
            band = StaffInterest.Unlikely;
            score = Math.Min(score, -21);
        }
        return new(band, score, reasons, noClearUpgrade);
    }
    private static bool MatchesTrainingJob(StaffRow person, StaffSearchProfile profile, bool includeUnassigned,
        bool includeOtherTrainingJobs)
    {
        if (profile.CategoryKey is null) return true;
        string wanted = DesiredJob(profile);
        if (!person.NoClubRecord && person.JobKey == wanted) return true;
        bool documentedFit = person.SecondaryJobKey == wanted || JobPreference(person, profile) is >= 15;
        return documentedFit && (person.NoClubRecord ? includeUnassigned : includeOtherTrainingJobs);
    }

    public static IReadOnlyList<StaffCandidate> Rank(StaffRecruitmentResult data, StaffSearchProfile profile, long offeredWage = 0, bool ignoreInterest = false, string search = "", string? currentJob = null, string targetSquad = "any", string currentSquad = "any", int minimumYouthWork = 12, int? currentJobCode = null, bool includeUnassigned = false, bool includeOtherTrainingJobs = false)
    {
        if (data.Status != "ready") return [];
        // Avoid treating the easiest of two concurrent employers as the only job to leave.
        return data.Staff.Where(p => !p.IsHumanManager && p.ClubUid != data.ClubUid)
            .GroupBy(p => p.Uid).Select(g => g.OrderByDescending(p => p.ClubReputation ?? int.MaxValue).ThenByDescending(p => p.Wage).First())
            .Where(p => profile.Key != "doctor" || p.JobKey == "doctor")
            .Where(p => MatchesTrainingJob(p, profile, includeUnassigned, includeOtherTrainingJobs))
            .Where(p => includeUnassigned && p.NoClubRecord || string.IsNullOrEmpty(currentJob) || (currentJob == "__unknown"
                ? !p.JobCode.HasValue || !Roles.Any(r => r.Key == p.JobKey)
                : p.JobCode.HasValue && p.JobKey == currentJob))
            .Where(p => includeUnassigned && p.NoClubRecord || !currentJobCode.HasValue || currentJobCode is >= 0 and <= 255 && AnalystJob(p) == (currentJobCode.Value & 254))
            .Where(p => StaffSquads.Matches(p, currentSquad))
            .Where(p => !StaffSquads.Youth(targetSquad) || !StaffSquads.UsesYouthWork(profile) ||
                Attribute(p, "working_with_youngsters") is int youth && youth >= Math.Clamp(minimumYouthWork, 1, 20))
            .Select(p => (Person: p, Profile: profile.Key == "__all" ? CurrentProfile(p) ?? AllRoles : profile))
            .Select(x =>
            {
                var coaching = CoachingStars.Calculate(x.Person);
                var rating = x.Profile.CategoryKey is string key
                    ? coaching.Single(c => c.Category.Key == key)
                    : coaching.Where(c => c.Score.HasValue).OrderByDescending(c => c.Score).FirstOrDefault();
                double? quality = x.Profile.CategoryKey is null ? Quality(x.Person, x.Profile) : rating?.Score / 15.0;
                return (x.Person, x.Profile, Quality: quality, Rating: rating);
            })
            .Where(x => x.Profile.CategoryKey is null || x.Quality.HasValue)
            .Select(x => new StaffCandidate(x.Person, x.Profile, x.Quality,
                StaffSquads.ForTarget(Estimate(x.Person, x.Profile, data, offeredWage, currentJobCode), x.Person, targetSquad), x.Rating)
                { TargetJobCode = currentJobCode })
            .Where(c => (ignoreInterest || c.Interest.Band != StaffInterest.Unlikely) &&
                (string.IsNullOrWhiteSpace(search) || TextSearch.Contains(c.Name, search) || TextSearch.Contains(c.Club, search) || TextSearch.Contains(c.CurrentRole, search) || c.Person.SecondaryJobCode.HasValue && TextSearch.Contains(c.Person.SecondaryRoleDisplay, search) || TextSearch.Contains(c.Team, search) || c.Person.TeamId?.ToString().Contains(search) == true || c.Person.Uid.ToString().Contains(search) || c.Person.Id?.ToString().Contains(search) == true))
            .OrderBy(c => StaffSquads.AssignmentPriority(c.Person, targetSquad)).ThenByDescending(c => c.Quality.HasValue).ThenByDescending(c => c.Quality).ThenByDescending(c => ignoreInterest ? 0 : c.Interest.Score).ThenBy(c => c.Name).ThenBy(c => c.Person.Uid).ToArray();
    }
}
