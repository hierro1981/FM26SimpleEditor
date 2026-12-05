namespace FM26SimpleEditor;

public sealed class PlayerSearchForm : Form
{
    private sealed record PositionChoice(string? Key)
    {
        public override string ToString() => Key is null ? L10n.Get("PlayerSearchNoRole") : Labels.Position(Key, L10n.IsItalian);
    }
    private readonly ComboBox position = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox role = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly List<(string Key, NumericUpDown Min, CheckBox Show)> fields = [];
    private readonly CheckBox excludeClub = new() { AutoSize = true, Text = L10n.Get("PlayerSearchExcludeClub") };
    public bool TargetChanged { get; private set; }
    public bool ExcludeClub => excludeClub.Checked;
    public SquadTarget? Target => position.SelectedItem is PositionChoice { Key: string key } ? new(key, (role.SelectedItem as TacticalRoleDefinition)?.Id) : null;
    public Dictionary<string, int> Minimums => fields.Where(f => f.Min.Value > 0).ToDictionary(f => f.Key, f => (int)f.Min.Value);
    public string[] Columns => fields.Where(f => f.Show.Checked).Select(f => f.Key).ToArray();

    public PlayerSearchForm(SquadTarget? target, IReadOnlyDictionary<string, int> minimums, string[] columns, bool multipleTargets, bool excludeCurrentClub)
    {
        Text = L10n.Get("PlayerSearchAdvanced"); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(640, 590); MinimumSize = new Size(470, 390); StartPosition = FormStartPosition.CenterParent;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(12) };
        root.RowStyles.Add(new(SizeType.AutoSize)); root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.AutoSize)); root.RowStyles.Add(new(SizeType.Percent, 100)); root.RowStyles.Add(new(SizeType.AutoSize));
        var selectors = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2 };
        selectors.ColumnStyles.Add(new(SizeType.Percent, 37)); selectors.ColumnStyles.Add(new(SizeType.Percent, 63));
        selectors.Controls.Add(position, 0, 0); selectors.Controls.Add(role, 1, 0);
        root.Controls.Add(selectors, 0, 0);
        var hints = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        hints.Controls.Add(new Label { AutoSize = true, Text = L10n.Get("PlayerSearchRoleHint") });
        if (multipleTargets) hints.Controls.Add(new Label { AutoSize = true, Text = L10n.Get("PlayerSearchBothHint") });
        excludeClub.Checked = excludeCurrentClub; excludeClub.Visible = excludeCurrentClub;
        if (excludeCurrentClub) hints.Controls.Add(excludeClub);
        root.Controls.Add(hints, 0, 1);
        root.Controls.Add(new Label { AutoSize = true, Text = L10n.Get("PlayerSearchAttributeHint") }, 0, 2);
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
        grid.ColumnStyles.Add(new(SizeType.Percent, 100)); grid.ColumnStyles.Add(new(SizeType.Absolute, 90)); grid.ColumnStyles.Add(new(SizeType.Absolute, 120));
        grid.Controls.Add(new Label { AutoSize = true, Text = L10n.Get("PlayerSearchAttribute") }, 0, 0);
        grid.Controls.Add(new Label { AutoSize = true, Text = L10n.Get("PlayerSearchMinimum") }, 1, 0);
        grid.Controls.Add(new Label { AutoSize = true, Text = L10n.Get("PlayerSearchShowColumn") }, 2, 0);
        foreach (var key in Labels.SearchAttributes.OrderBy(k => Labels.Attribute(k, L10n.IsItalian), StringComparer.Create(L10n.Culture, true)))
        {
            string label = Labels.Attribute(key, L10n.IsItalian);
            var min = new NumericUpDown { Width = 62, Minimum = 0, Maximum = 20, Value = minimums.GetValueOrDefault(key), AccessibleName = label + " · " + L10n.Get("PlayerSearchMinimum") };
            var show = new CheckBox { AutoSize = true, Checked = columns.Contains(key), AccessibleName = label + " · " + L10n.Get("PlayerSearchShowColumn") };
            fields.Add((key, min, show));
            grid.Controls.Add(new Label { AutoSize = true, Anchor = AnchorStyles.Left, Text = label }, 0, fields.Count);
            grid.Controls.Add(min, 1, fields.Count); grid.Controls.Add(show, 2, fields.Count);
        }
        scroll.Controls.Add(grid); root.Controls.Add(scroll, 0, 3);
        position.Items.Add(new PositionChoice(null));
        position.Items.AddRange(PositionScheme.Order.Select(key => (object)new PositionChoice(key)).ToArray());
        void BindRoles(string? id)
        {
            role.Items.Clear();
            role.Items.Add(L10n.Get("TacticalGeneric"));
            if (position.SelectedItem is PositionChoice { Key: string key })
                role.Items.AddRange(TacticalRoles.ForPosition(key).OrderBy(r => r.Label).Cast<object>().ToArray());
            role.Enabled = role.Items.Count > 1;
            role.SelectedIndex = Enumerable.Range(1, role.Items.Count - 1).FirstOrDefault(i => ((TacticalRoleDefinition)role.Items[i]).Id == id);
        }
        position.SelectedIndexChanged += (_, _) => BindRoles(null);
        position.SelectedIndex = target is null ? 0 : Array.IndexOf(PositionScheme.Order.ToArray(), target.Position) + 1;
        BindRoles(target?.RoleId);
        position.SelectedIndexChanged += (_, _) => TargetChanged = true;
        role.SelectedIndexChanged += (_, _) => TargetChanged = true;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var ok = new Button { AutoSize = true, Text = L10n.Get("PlayerSearchApply"), DialogResult = DialogResult.OK };
        var cancel = new Button { AutoSize = true, Text = L10n.Get("OptionsCancel"), DialogResult = DialogResult.Cancel };
        actions.Controls.AddRange([ok, cancel]); root.Controls.Add(actions, 0, 4);
        AcceptButton = ok; CancelButton = cancel; Controls.Add(root);
    }
}
