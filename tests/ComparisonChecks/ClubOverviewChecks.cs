using FM26SimpleEditor;

internal static class ClubOverviewChecks
{
    private static IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(All(x)));

    public static void Run(Action<bool, string> check)
    {
        CheckTranslations(check);
        CheckAllocation(check);
        using var host = new Form { Size = new Size(1100, 750) };
        using var squad = new MySquadPanel { Dock = DockStyle.Fill };
        host.Controls.Add(squad); host.Show(); Application.DoEvents();
        var views = All(squad).OfType<TabControl>().First();
        var requests = new List<string>();
        var club = new ManagedSquad
        {
            ClubUid = 10, Balance = 500, FirstTeamId = 20, TeamIds = [20, 21],
            Teams = [new() { TeamId = 20, Slot = 0 }, new() { TeamId = 21, Slot = 1, Name = "U20" }]
        };
        squad.ClubOverviewRequested += (id, kind) => { if (id == 10) requests.Add(kind); };
        squad.SetData(new MySquadResult { Status = "ready", Clubs = [club] });
        check(requests.Count == 0, "club extension does not load on the roster tab");
        views.SelectedIndex = 6;
        check(requests.SequenceEqual(new[] { "finance" }), "finance history loads on demand");
        var finance = All(squad).OfType<DataGridView>().Single(g => g.Name == "ClubFinanceMonths");
        squad.SetClubOverview(new()
        {
            ClubUid = 10, Kind = "finance", Status = "ready",
            Months = [new() { Month = new(2028, 1, 1), Income = 20, Expenditure = 30, Net = -10 },
                      new() { Month = new(2028, 2, 1), Income = 40, Expenditure = 5, Net = 35 }]
        });
        check(finance.Rows.Count == 2 && (long)finance.Rows[0].Cells["FinanceNet"].Value! == 35L,
            "monthly finance grid orders months newest first and preserves numeric values");
        var save = All(squad).OfType<Button>().Single(b => b.Name == "SaveClubBalance");
        check(!save.Enabled && All(squad).OfType<NumericUpDown>().Single(n => n.Maximum == int.MaxValue).Enabled, "the balance remains editable when reading history");

        views.SelectedIndex = 7;
        check(requests.SequenceEqual(new[] { "finance", "training" }), "training assignments load on demand");
        StaffRow Coach(uint uid, uint team, string name, int attribute) => new()
        {
            Uid = uid, Name = name, TeamId = team, HasContract = true, JobKey = "fitness_coach",
            Attributes = new() { ["coaching_fitness"] = attribute, 
                ["motivating"] = attribute, ["determination"] = attribute, ["discipline"] = attribute }
        };
        squad.SetClubOverview(new()
        {
            ClubUid = 10, Kind = "training", Status = "ready",
            Staff = [Coach(1, 20, "Assigned", 10), Coach(2, 20, "Stronger", 20), Coach(3, 21, "Youth", 19)],
            Teams = [new() { TeamId = 20, Assignments = [new() { StaffUid = 1, Categories = ["Fitness"] }] },
                     new() { TeamId = 21, Assignments = null }]
        });
        var coaching = All(squad).OfType<DataGridView>().Single(g => g.Name == "ClubTrainingAssignments");
        check(All(squad).OfType<Button>().Single(b => b.Name == "TrainingOptimize").Enabled,
            "the selected squad can request a training allocation when coaches are available");
        DataGridViewRow Fitness() => coaching.Rows.Cast<DataGridViewRow>().Single(r => (string?)r.Cells["TrainingCategory"].Value == L10n.Get("CoachingCategory_Fitness"));
        check(coaching.Rows.Count == 9 && Fitness().Cells["TrainingAssigned"].Value!.ToString()!.Contains("Assigned") &&
            Fitness().Cells["TrainingAlternatives"].Value!.ToString()!.Contains("Stronger") &&
            !Fitness().Cells["TrainingAlternatives"].Value!.ToString()!.Contains("Youth"),
            "training compares the saved coach with alternatives from the selected squad");
        All(squad).OfType<ComboBox>().Single(c => c.Name == "TrainingTeam").SelectedIndex = 1;
        check((string?)Fitness().Cells["TrainingAssigned"].Value == "—" &&
            Fitness().Cells["TrainingAlternatives"].Value!.ToString()!.Contains("Youth"),
            "unknown assignments and eligible alternatives stay separate");
        squad.ClearForSave(false);
        check(coaching.Rows.Count == 0 && finance.Rows.Count == 0, "switching saves clears club data");
        host.Close();
    }

    private static void CheckAllocation(Action<bool, string> check)
    {
        TrainingAllocationChoice[] choices = [
            new(1, 0, 10), new(1, 1, 9), new(2, 0, 8), new(2, 1, 2), new(2, 2, 1)
        ];
        var strict = TrainingAllocation.Optimize(3, 1, choices);
        check(strict.Count == 2 && strict.Sum(c => c.HalfStars) == 17 && strict.Single(c => c.Category == 1).CoachUid == 1,
            "allocation optimizes jointly instead of picking the first category greedily");
        var relaxed = TrainingAllocation.Optimize(3, 2, choices);
        check(relaxed.Count == 3 && relaxed.Sum(c => c.HalfStars) == 20,
            "allocation recomputes coverage and stars under a higher cap");
        check(TrainingAllocation.Optimize(1, 2, [new(1, 0, 8), new(2, 0, 8, true)]).Single().CoachUid == 2,
            "ties retain existing assignments when possible");
    }

    private static void CheckTranslations(Action<bool, string> check)
    {
        var resources = new System.Resources.ResourceManager("FM26SimpleEditor.Resources.Strings", typeof(L10n).Assembly);
        string[] context = ["ClubFinancesTab", "ClubBalance", "ResetPendingBalance", "PendingBalanceHint", "StaffFirstTeam",
            "StaffSubteamSlot", "StaffAdditionalSquad", "StaffSecondaryJob", "StaffUnmappedJob",
            "StaffJobPreferenceScore", "StaffJobPreferences", "StaffJobPreferencesNote", "RecruitJobPreference",
            "PlanAttributeComparison", "StaffCoachingEstimate", "Backend_ClubFinanceHistory", "Backend_ClubTrainingAssignments",
            "Backend_StaffClub", "Backend_StaffProfiles", "Backend_StaffRows", "Backend_StaffPeople"];
        var keys = L10n.Keys.Where(k => k.StartsWith("ClubOverview", StringComparison.Ordinal)
            || k.StartsWith("Finance", StringComparison.Ordinal) || k.StartsWith("Training", StringComparison.Ordinal)
            || k.StartsWith("CoachingCategory_", StringComparison.Ordinal) || k.StartsWith("StaffJob_", StringComparison.Ordinal))
            .Concat(context).Append("ClubTrainingTab").Distinct();
        string original = L10n.Language;
        try
        {
            foreach (string language in new[] { "en", "fr", "de" })
            {
                var set = resources.GetResourceSet(System.Globalization.CultureInfo.GetCultureInfo(language), true, false)!;
                var missing = keys.Where(k => string.IsNullOrWhiteSpace(set.GetString(k))).ToArray();
                check(missing.Length == 0, language + " club overview labels without fallback: " + string.Join(", ", missing));
                L10n.SetLanguage(language);
                check(L10n.Backend("Lettura dello storico finanziario") == set.GetString("Backend_ClubFinanceHistory")
                    && L10n.Backend("Lettura delle assegnazioni di allenamento") == set.GetString("Backend_ClubTrainingAssignments"),
                    language + " finance and coaching progress messages");
            }
        }
        finally { L10n.SetLanguage(original); }
    }

}
