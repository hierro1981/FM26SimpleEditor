namespace FM26SimpleEditor;

public sealed class ClubOverviewResult
{
    public uint ClubUid { get; set; }
    public string Kind { get; set; } = "";
    public string Status { get; set; } = "none";
    public string? Error { get; set; }
    public List<FinanceMonthRow> Months { get; set; } = [];
    public List<TeamCoaching> Teams { get; set; } = [];
    public List<StaffRow> Staff { get; set; } = [];
}

public sealed class FinanceMonthRow
{
    public DateTime Month { get; set; }
    public long Income { get; set; }
    public long Expenditure { get; set; }
    public long Net { get; set; }
    public long TransferSpend { get; set; }
    public long Wages { get; set; }
}

public sealed class TeamCoaching
{
    public uint TeamId { get; set; }
    public List<CoachAssignmentRow>? Assignments { get; set; }
}

public sealed class CoachAssignmentRow
{
    public uint? StaffUid { get; set; }
    public uint PersonSelector { get; set; }
    public List<string> Categories { get; set; } = [];
}

internal static class ClubOverviewGrid
{
    public static DataGridView Create(string name) => new()
    {
        Name = name, Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
        AllowUserToDeleteRows = false, MultiSelect = false, RowHeadersVisible = false,
        BackgroundColor = SystemColors.Window, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        ScrollBars = ScrollBars.Both, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
        ColumnHeadersDefaultCellStyle = new() { WrapMode = DataGridViewTriState.True }
    };

    public static void Column(DataGridView grid, string key, int width, bool numeric = false, bool fill = false)
    {
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = key, HeaderText = L10n.Get(key), Width = width, MinimumWidth = width,
            AutoSizeMode = fill ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None,
            SortMode = DataGridViewColumnSortMode.Automatic,
            DefaultCellStyle = new() {
                Alignment = numeric ? DataGridViewContentAlignment.MiddleRight : DataGridViewContentAlignment.MiddleLeft,
                Format = numeric ? "N0" : "", FormatProvider = L10n.Culture, NullValue = "—",
                WrapMode = fill ? DataGridViewTriState.True : DataGridViewTriState.False
            }
        });
    }

    public static void Language(DataGridView grid)
    {
        foreach (DataGridViewColumn col in grid.Columns)
        {
            col.HeaderText = L10n.Get(col.Name);
            col.DefaultCellStyle.FormatProvider = L10n.Culture;
        }
    }

    public static TableLayoutPanel Layout(Control header, Control grid)
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new(8) };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(grid, 0, 1);
        return layout;
    }
}

internal sealed class ClubFinancePanel : UserControl
{
    private readonly DataGridView grid = ClubOverviewGrid.Create("ClubFinanceMonths");
    private readonly Label note = new() { AutoSize = true, Margin = new(3, 5, 3, 8) };
    private ClubOverviewResult? data;

    public ClubFinancePanel()
    {
        Dock = DockStyle.Fill;
        ClubOverviewGrid.Column(grid, "FinanceMonth", 125);
        grid.Columns[0].DefaultCellStyle.Format = "MMM yyyy";
        grid.Columns[0].ValueType = typeof(DateTime);
        foreach (string key in new[] { "FinanceIncome", "FinanceExpenditure", "FinanceNet", "FinanceTransferSpend", "FinanceWages" })
        {
            ClubOverviewGrid.Column(grid, key, 125, numeric: true);
            grid.Columns[key].ValueType = typeof(long);
        }
        grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == grid.Columns["FinanceNet"].Index && e.Value is long amount)
                e.CellStyle!.ForeColor = amount < 0 ? Color.Firebrick : amount > 0 ? Color.DarkGreen : SystemColors.ControlText;
        };
        Controls.Add(ClubOverviewGrid.Layout(note, grid));
    }

    public bool LoadedFor(uint club) => data?.ClubUid == club;
    public void SetData(ClubOverviewResult? data) { this.data = data; RefreshData(); }

    public void RefreshData()
    {
        ClubOverviewGrid.Language(grid);
        grid.Rows.Clear();
        foreach (var m in (data?.Months ?? []).OrderByDescending(m => m.Month))
            grid.Rows.Add(m.Month, m.Income, m.Expenditure, m.Net, m.TransferSpend, m.Wages);
        grid.Sort(grid.Columns[0], System.ComponentModel.ListSortDirection.Descending);
        grid.ClearSelection();
        note.Text = L10n.Get(grid.Rows.Count > 0 ? "FinanceMonthlyNote" : "FinanceMonthlyUnavailable");
    }
}

internal sealed class ClubTrainingPanel : UserControl
{
    private readonly DataGridView grid = ClubOverviewGrid.Create("ClubTrainingAssignments");
    private readonly ComboBox teams = new() { Name = "TrainingTeam", DropDownStyle = ComboBoxStyle.DropDownList, Width = 235 };
    private readonly Label teamLabel = new() { AutoSize = true, Margin = new(3, 7, 3, 0) };
    private readonly Label note = new() { AutoSize = true, Dock = DockStyle.Fill, Margin = new(3, 3, 3, 8) };
    private readonly Button optimize = new() { Name = "TrainingOptimize", AutoSize = true, Enabled = false };
    private ClubOverviewResult? data;
    private ManagedSquad? club;
    private bool binding;
    private sealed record TeamChoice(uint Id, string Title) { public override string ToString() => Title; }

    public ClubTrainingPanel()
    {
        Dock = DockStyle.Fill;
        grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;
        ClubOverviewGrid.Column(grid, "TrainingCategory", 175);
        ClubOverviewGrid.Column(grid, "TrainingAssigned", 180, fill: true);
        ClubOverviewGrid.Column(grid, "TrainingAlternatives", 205, fill: true);
        var header = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        header.Controls.AddRange([teamLabel, teams, optimize]);
        optimize.Click += (_, _) => OpenAllocation();
        var above = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 2 };
        above.Controls.Add(header, 0, 0);
        above.Controls.Add(note, 0, 1);
        teams.SelectedIndexChanged += (_, _) => { if (!binding) Render(); };
        Controls.Add(ClubOverviewGrid.Layout(above, grid));
    }

    public bool LoadedFor(uint uid) => data?.ClubUid == uid;
    public void SetData(ManagedSquad? club, ClubOverviewResult? data)
    {
        this.club = club;
        this.data = data;
        RefreshData();
    }

    public void RefreshData()
    {
        ClubOverviewGrid.Language(grid);
        optimize.Text = L10n.Get("TrainingOptimize");
        teamLabel.Text = L10n.Get("TrainingTeam");
        uint? previous = (teams.SelectedItem as TeamChoice)?.Id;
        binding = true;
        teams.Items.Clear();
        if (club is not null)
        {
            foreach (var team in club.Teams.OrderBy(t => t.Slot ?? int.MaxValue).ThenBy(t => t.TeamId))
            {
                string name = team.TeamId == club.FirstTeamId ? L10n.Get("StaffFirstTeam") :
                    !string.IsNullOrWhiteSpace(team.Name) ? team.Name! :
                    team.Slot is int slot ? L10n.Format("StaffSubteamSlot", slot) : L10n.Get("StaffAdditionalSquad") + " · ID " + team.TeamId;
                teams.Items.Add(new TeamChoice(team.TeamId, name));
            }
        }
        teams.Enabled = teams.Items.Count > 0;
        if (teams.Items.Count > 0)
            teams.SelectedIndex = Math.Max(0, teams.Items.Cast<TeamChoice>().ToList().FindIndex(t => t.Id == previous));
        binding = false;
        Render();
    }

    private void OpenAllocation()
    {
        if (teams.SelectedItem is not TeamChoice team || data?.Status != "ready") return;
        var assignments = data.Teams.SingleOrDefault(t => t.TeamId == team.Id)?.Assignments;
        using var form = new TrainingAllocationForm(team.Id, StaffFor(team.Id).Values, assignments);
        form.ShowDialog(this);
    }

    private Dictionary<uint, StaffRow> StaffFor(uint teamId) => data!.Staff.GroupBy(p => p.Uid)
        .ToDictionary(g => g.Key, g => g.FirstOrDefault(p => p.TeamId == teamId) ?? g.First());

    private void Render()
    {
        grid.Rows.Clear();
        optimize.Enabled = false;
        if (teams.SelectedItem is not TeamChoice team || data?.Status != "ready")
        {
            note.Text = L10n.Get("TrainingUnavailable");
            return;
        }
        var assignments = data.Teams.SingleOrDefault(t => t.TeamId == team.Id)?.Assignments;
        note.Text = L10n.Get(assignments is null ? "TrainingAssignmentsUnconfirmed" : "TrainingEstimateNote");
        var staff = StaffFor(team.Id);
        optimize.Enabled = staff.Values.Any(p => p.HasTeamAssignment && p.TeamId == team.Id && !p.IsHumanManager && !p.NoClubRecord);
        var ratings = staff.Values.ToDictionary(p => p.Uid, CoachingStars.Calculate);
        foreach (var category in CoachingStars.Categories)
        {
            var assigned = (assignments ?? []).Where(a => a.Categories.Contains(category.Key))
                .DistinctBy(a => (a.StaffUid, a.StaffUid is null ? a.PersonSelector : 0u)).ToArray();
            var assignedIds = assigned.Select(a => a.StaffUid).ToHashSet();
            CoachingRating Rating(uint uid) => ratings[uid].Single(r => r.Category.Key == category.Key);
            string Display(StaffRow p) => Rating(p.Uid).Stars is double stars
                ? $"{p.Name} · {stars.ToString("0.#", L10n.Culture)} ★" : p.Name;
            string current = assignments is null ? "—" : assigned.Length == 0 ? L10n.Get("TrainingNoAssignment") :
                string.Join(Environment.NewLine, assigned.Select(a => a.StaffUid is uint id && staff.TryGetValue(id, out var p)
                    ? Display(p) : L10n.Format("TrainingUnknownCoach", a.StaffUid ?? a.PersonSelector)));
            var profile = StaffRecruitment.Training.Single(p => p.CategoryKey == category.Key);
            string[] best = staff.Values.Where(p => p.HasTeamAssignment && p.TeamId == team.Id && !assignedIds.Contains(p.Uid)
                    && TrainingPool.CanRecommend(p, profile) && Rating(p.Uid).Score.HasValue)
                .OrderByDescending(p => Rating(p.Uid).Score).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(p => p.Uid).Take(3).Select(Display).ToArray();
            grid.Rows.Add(L10n.Get("CoachingCategory_" + category.Key), current, best.Length == 0 ? "—" : string.Join(Environment.NewLine, best));
        }
        grid.ClearSelection();
    }
}

public static class TrainingPool
{
    public static bool CanRecommend(StaffRow person, StaffSearchProfile profile)
    {
        if (person.IsHumanManager || person.NoClubRecord) return false;
        string wanted = StaffRecruitment.DesiredJob(profile);
        return person.JobKey == wanted || person.SecondaryJobKey == wanted
            || StaffRecruitment.JobPreference(person, profile) is >= 12
            || (wanted == "coach" && person.JobKey is ("manager" or "assistant_manager" or "head_youth_development"));
    }
}
