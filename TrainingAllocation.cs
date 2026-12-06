using System.Numerics;

namespace FM26SimpleEditor;

public sealed record TrainingAllocationChoice(uint CoachUid, int Category, int HalfStars, bool AlreadyAssigned = false);

public static class TrainingAllocation
{
    private sealed record Plan(int Stars, int Retained, TrainingAllocationChoice[] Choices);

    // One lead per category. Maximise coverage, then total stars, then unchanged assignments.
    public static IReadOnlyList<TrainingAllocationChoice> Optimize(int categoryCount, int maxPerCoach,
        IEnumerable<TrainingAllocationChoice> choices)
    {
        if (categoryCount is < 1 or > 9 || maxPerCoach < 1) throw new ArgumentOutOfRangeException();
        var plans = new Plan?[1 << categoryCount];
        plans[0] = new(0, 0, []);
        foreach (var coach in choices.GroupBy(c => c.CoachUid).OrderBy(g => g.Key))
        {
            var options = coach.OrderBy(c => c.Category).ToArray();
            int mask = options.Aggregate(0, (m, option) => m | (1 << option.Category));
            var subsets = new List<(int Mask, int Stars, int Retained, TrainingAllocationChoice[] Choices)>();
            for (int sub = mask; sub > 0; sub = (sub - 1) & mask)
            {
                if (BitOperations.PopCount((uint)sub) > maxPerCoach) continue;
                var selected = options.Where(c => (sub & (1 << c.Category)) != 0).ToArray();
                subsets.Add((sub, selected.Sum(c => c.HalfStars), selected.Count(c => c.AlreadyAssigned), selected));
            }
            var next = (Plan?[])plans.Clone();
            for (int used = 0; used < plans.Length; used++)
            {
                if (plans[used] is not Plan plan) continue;
                foreach (var subset in subsets)
                {
                    if ((used & subset.Mask) != 0) continue;
                    int combined = used | subset.Mask;
                    int stars = plan.Stars + subset.Stars, retained = plan.Retained + subset.Retained;
                    if (next[combined] is not Plan old || stars > old.Stars || (stars == old.Stars && retained > old.Retained))
                        next[combined] = new(stars, retained, [..plan.Choices, ..subset.Choices]);
                }
            }
            plans = next;
        }
        var best = Enumerable.Range(0, plans.Length).Where(i => plans[i] is not null)
            .OrderByDescending(i => BitOperations.PopCount((uint)i))
            .ThenByDescending(i => plans[i]!.Stars).ThenByDescending(i => plans[i]!.Retained).First();
        return plans[best]!.Choices.OrderBy(c => c.Category).ToArray();
    }
}

internal sealed class TrainingAllocationForm : Form
{
    public TrainingAllocationForm(uint teamId, IEnumerable<StaffRow> people, IReadOnlyList<CoachAssignmentRow>? assignments)
    {
        Text = L10n.Get("TrainingAllocationTitle"); StartPosition = FormStartPosition.CenterParent;
        Size = new(930, 600); MinimumSize = new(610, 415);
        var categories = CoachingStars.Categories.ToArray();
        var staff = people.ToDictionary(p => p.Uid);
        var ratings = staff.Values.ToDictionary(p => p.Uid, p => CoachingStars.Calculate(p).ToDictionary(r => r.Category.Key));
        var candidates = new List<TrainingAllocationChoice>();
        var baseline = new (string Name, double? Stars)[categories.Length];
        for (int index = 0; index < categories.Length; index++)
        {
            var key = categories[index].Key;
            var assigned = (assignments ?? []).Where(a => a.Categories.Contains(key)).ToArray();
            var ids = assigned.Select(a => a.StaffUid).OfType<uint>().ToHashSet();
            var best = ids.Where(id => ratings.ContainsKey(id) && ratings[id][key].Stars.HasValue)
                .OrderByDescending(id => ratings[id][key].Stars).ThenBy(id => id).Select(id => (uint?)id).FirstOrDefault();
            bool unknown = assignments is null || assigned.Any(a => a.StaffUid is not uint id || !ratings.TryGetValue(id, out var r) || !r[key].Stars.HasValue);
            baseline[index] = (best is uint uid ? staff[uid].Name : assigned.Length == 0 && !unknown ? L10n.Get("TrainingNoAssignment") : "—",
                unknown ? null : best is uint known ? ratings[known][key].Stars : 0);
            var profile = StaffRecruitment.Training.Single(p => p.CategoryKey == key);
            foreach (var person in staff.Values)
                if (person.HasTeamAssignment && person.TeamId == teamId && !person.IsHumanManager && !person.NoClubRecord &&
                    (ids.Contains(person.Uid) || TrainingPool.CanRecommend(person, profile)) && ratings[person.Uid][key].Stars is double stars)
                    candidates.Add(new(person.Uid, index, (int)Math.Round(stars * 2), ids.Contains(person.Uid)));
        }
        var grid = ClubOverviewGrid.Create("TrainingAllocationGrid");
        ClubOverviewGrid.Column(grid, "TrainingCategory", 145);
        ClubOverviewGrid.Column(grid, "TrainingAllocationCurrent", 120, fill: true);
        ClubOverviewGrid.Column(grid, "TrainingAllocationCurrentStars", 76, numeric: true);
        ClubOverviewGrid.Column(grid, "TrainingAllocationSuggested", 120, fill: true);
        ClubOverviewGrid.Column(grid, "TrainingAllocationProposedStars", 78, numeric: true);
        ClubOverviewGrid.Column(grid, "TrainingAllocationDelta", 68, numeric: true);
        foreach (string key in new[] { "TrainingAllocationCurrentStars", "TrainingAllocationProposedStars", "TrainingAllocationDelta" })
            grid.Columns[key].DefaultCellStyle.Format = key == "TrainingAllocationDelta" ? "+0.#;-0.#;0" : "0.#";
        var cap = new NumericUpDown { Name = "TrainingAllocationLimit", Minimum = 1, Maximum = categories.Length, Value = 2, Width = 60 };
        var controls = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        controls.Controls.AddRange([new Label { Text = L10n.Get("TrainingAllocationLimit"), AutoSize = true, Margin = new(3, 6, 3, 3) }, cap]);
        var method = new Label { Text = L10n.Get("TrainingAllocationMethod"), AutoSize = true, Dock = DockStyle.Fill, MaximumSize = new(800, 0) };
        var totals = new Label { Name = "TrainingAllocationTotals", AutoSize = true, Dock = DockStyle.Fill, Padding = new(3, 6, 3, 6) };
        var close = new Button { Text = L10n.Get("TrainingAllocationClose"), DialogResult = DialogResult.Cancel, AutoSize = true, Anchor = AnchorStyles.Right };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(10), RowCount = 5, ColumnCount = 1 };
        for (int i = 0; i < 5; i++) layout.RowStyles.Add(new(i == 2 ? SizeType.Percent : SizeType.AutoSize, i == 2 ? 100 : 0));
        layout.Controls.Add(controls, 0, 0); layout.Controls.Add(method, 0, 1); layout.Controls.Add(grid, 0, 2);
        layout.Controls.Add(totals, 0, 3); layout.Controls.Add(close, 0, 4); Controls.Add(layout); CancelButton = close;
        layout.SizeChanged += (_, _) => method.MaximumSize = new(Math.Max(250, layout.ClientSize.Width - 28), 0);
        void Render()
        {
            var plan = TrainingAllocation.Optimize(categories.Length, (int)cap.Value, candidates).ToDictionary(c => c.Category);
            double current = 0, proposed = 0;
            int comparable = 0;
            grid.Rows.Clear();
            for (int i = 0; i < categories.Length; i++)
            {
                var choice = plan.GetValueOrDefault(i);
                double stars = (choice?.HalfStars ?? 0) / 2.0;
                var saved = baseline[i];
                double? delta = stars - saved.Stars;
                if (saved.Stars is double old) { comparable++; current += old; proposed += stars; }
                int at = grid.Rows.Add(L10n.Get("CoachingCategory_" + categories[i].Key), saved.Name, saved.Stars,
                    choice is null ? L10n.Get("TrainingNoAssignment") : staff[choice.CoachUid].Name, stars, delta);
                if (delta is > 0 or < 0) grid.Rows[at].Cells["TrainingAllocationDelta"].Style.ForeColor = delta > 0 ? Color.DarkGreen : Color.Firebrick;
            }
            totals.Text = L10n.Format("TrainingAllocationTotals", plan.Count, categories.Length, plan.Values.Sum(c => c.HalfStars) / 2.0)
                + Environment.NewLine + (comparable == 0 ? L10n.Get("TrainingAllocationNoBaseline") :
                    L10n.Format("TrainingAllocationCompared", comparable, categories.Length, current, proposed, proposed - current));
            grid.ClearSelection();
        }
        cap.ValueChanged += (_, _) => Render();
        Render();
    }
}
