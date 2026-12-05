using System.Collections;
using System.Net.Http;
using System.Resources;
using System.Text.Json;
using System.Text.RegularExpressions;
using FM26SimpleEditor;

internal static class LocalizationChecks
{
    private static IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(All(x)));
    public static void Run(Action<bool, string> check)
    {
        using (var host = new Form())
        using (var squad = new MySquadPanel())
        {
            host.Controls.Add(squad); host.Show(); Application.DoEvents();
            squad.SetData(new MySquadResult { Status = "ready", Clubs = [new ManagedSquad { ClubUid = 2229, ClubName = "Test", Balance = 112036341 }] });
            All(squad).OfType<TabControl>().First().SelectedIndex = 6; Application.DoEvents();
            var input = All(squad).OfType<NumericUpDown>().Single(n => n.Maximum == int.MaxValue);
            var button = All(squad).OfType<Button>().Single(b => b.Name == "SaveClubBalance");
            check(input.Enabled && input.Value == 112036341 && !button.Enabled, "current club balance initializes editable input");
            bool requested = false;
            squad.BalanceChanged += (uid, old, value) => requested = uid == 2229 && old == 112036341 && value == 112037341;
            input.Value += 1000;
            check(requested && button.Enabled, "balance edits queue club identity, original and new values");
            button.PerformClick();
            check(input.Value == 112036341 && !button.Enabled, "resetting the draft restores the original balance");
            squad.SetData(new MySquadResult { Status = "ready", Clubs = [new ManagedSquad { ClubUid = 2229, ClubName = "Test" }] });
            check(!input.Enabled && !button.Enabled, "unreadable balances cannot be edited");
            host.Close();
        }
        var resource = new ResourceManager("FM26SimpleEditor.Resources.Strings", typeof(L10n).Assembly);
        var english = resource.GetResourceSet(System.Globalization.CultureInfo.GetCultureInfo("en"), true, false)!;
        check(english is not null && english.Cast<DictionaryEntry>().Count() == L10n.Keys.Count, "English satellite contains every resource key");
        foreach (string key in L10n.Keys)
        {
            string it = L10n.Get(key, true), en = L10n.Get(key, false);
            var a = Regex.Matches(it, @"\{(\d+)(?:[^}]*)\}").Select(m => m.Groups[1].Value).Order().ToArray();
            var b = Regex.Matches(en, @"\{(\d+)(?:[^}]*)\}").Select(m => m.Groups[1].Value).Order().ToArray();
            if (string.IsNullOrEmpty(it) || string.IsNullOrEmpty(en) || !a.SequenceEqual(b)) throw new InvalidOperationException("Resource parity: " + key);
        }
        check(true, "all resource translations preserve format placeholders");
        L10n.SetLanguage("fr");
        check(L10n.Get("OptionsSave") == "Enregistrer" && L10n.Culture.Name == "fr-FR", "French resources and culture are active");
        L10n.SetLanguage("de");
        check(L10n.Get("OptionsSave") == "Speichern" && Labels.Attribute("technique", false) == "Technik", "German dynamic attribute labels use selected resources");
        check(L10n.Get("HistoryCANeedSaves") == "Use Add saves to compare CA at different dates.", "missing German text falls back to English");
        L10n.SetLanguage("it");
        string directory = Path.Combine(Path.GetTempPath(), "FM26-languages-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            check(!AppSettings.HasLanguage(directory), "first startup requests a language when no configuration exists");
            using (var initial = new InitialLanguageForm())
            {
                var selector = All(initial).OfType<ComboBox>().Single(c => c.Name == "InitialLanguage");
                check(selector.Items.Count == 4 && initial.Language == "it", "first-run language dialog offers supported languages");
                selector.SelectedIndex = 1;
                check(initial.Language == "en", "first-run language dialog returns English");
            }
            check(AppSettings.Load(directory).Language == "it", "missing configuration defaults to Italian");
            check(AppSettings.Load(directory).RecommendationCount == 10, "missing recommendation count defaults to ten");
            AppSettings.Save(directory, new AppSettings("en", 23));
            check(AppSettings.Load(directory) == new AppSettings("en", 23), "all options round trip together");
            check(AppSettings.HasLanguage(directory), "stored language avoids first-run prompt");
            AppSettings.Save(directory, "en");
            check(AppSettings.Load(directory).RecommendationCount == 23, "language-only compatibility save retains recommendation count");
            foreach (string invalidCount in new[] { "0", "101", "-2", "1.5", "null", "\"ten\"" })
            {
                File.WriteAllText(Path.Combine(directory, AppSettings.FileName), "{\"language\":\"en\",\"recommendationCount\":" + invalidCount + "}");
                check(AppSettings.Load(directory) == new AppSettings("en", 10), "invalid stored count falls back without losing language: " + invalidCount);
            }
            File.WriteAllText(Path.Combine(directory, AppSettings.FileName), "{\"language\":\"en\"}");
            check(AppSettings.Load(directory) == new AppSettings("en", 10), "old language-only configuration remains compatible");
            check(AppSettings.Load(directory).Language == "en" && JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, AppSettings.FileName))).RootElement.GetProperty("language").GetString() == "en", "language preference round-trips through local JSON");
            File.WriteAllText(Path.Combine(directory, AppSettings.FileName), "{broken");
            check(AppSettings.Load(directory).Language == "it" && !AppSettings.HasLanguage(directory), "malformed configuration requests a valid language");
            File.WriteAllText(Path.Combine(directory, AppSettings.FileName), "{\"language\":42}");
            check(AppSettings.Load(directory).Language == "it", "invalid configuration field type falls back safely");
            File.WriteAllText(Path.Combine(directory, AppSettings.FileName), "{\"language\":\"xx\"}");
            check(AppSettings.Load(directory).Language == "it", "unsupported stored language falls back safely");
            foreach (string code in new[] { "fr", "de" })
            {
                AppSettings.Save(directory, code);
                check(AppSettings.HasLanguage(directory) && AppSettings.Load(directory).Language == code, "new language preference persists: " + code);
            }
            AppSettings.Save(directory, "it");
            check(Directory.GetFiles(directory, "*.tmp").Length == 0, "atomic configuration save leaves no temporary file");
            bool denied = false;
            File.SetAttributes(Path.Combine(directory, AppSettings.FileName), FileAttributes.ReadOnly);
            try { AppSettings.Save(directory, "en"); } catch (Exception exc) when (exc is IOException or UnauthorizedAccessException) { denied = true; }
            check(denied && AppSettings.Load(directory).Language == "it" && Directory.GetFiles(directory, "*.tmp").Length == 0, "unwritable configuration preserves previous preference");
            File.SetAttributes(Path.Combine(directory, AppSettings.FileName), FileAttributes.Normal);
            check(AppSettings.Load(directory).CheckUpdates, "automatic update checks default to enabled");
            AppSettings.Save(directory, AppSettings.Load(directory) with { CheckUpdates = false });
            AppSettings.Save(directory, "it");
            check(!AppSettings.Load(directory).CheckUpdates, "opting out persists when other options change");
            AppSettings.Save(directory, AppSettings.Load(directory) with { PlayerSearchColumns = ["pace", "passing"] });
            AppSettings.Save(directory, "en");
            using var searchOptions = new OptionsForm(AppSettings.Load(directory));
            check(searchOptions.Settings.PlayerSearchColumns.SequenceEqual(new[] { "pace", "passing" }), "search columns persist through language and options changes");
            CheckDailyUpdates(check, directory);
            Ui(check, directory);
        }
        finally { L10n.SetLanguage("it"); Directory.Delete(directory, recursive: true); }
        check(UpdateChecker.TryVersion("v13", out var simple) && UpdateChecker.TryVersion("v13.0.0", out var full) && simple == full, "release version components normalize");
        check(UpdateChecker.TryVersion("v9", out var older) && UpdateChecker.TryVersion("v99", out var newer) && older < AppInfo.Version && newer > AppInfo.Version, "release version comparison is numeric");
        check(!UpdateChecker.TryVersion("v14-beta", out _) && !UpdateChecker.TryVersion("latest", out _) && !UpdateChecker.TryVersion("v999999999999", out _), "invalid and prerelease versions are rejected");
        string Json(string tag, string url, bool draft = false, bool pre = false) => JsonSerializer.Serialize(new { tag_name = tag, html_url = url, draft, prerelease = pre });
        check(UpdateChecker.Parse(Json("v99", AppInfo.RepositoryUrl + "/releases/tag/v99"))?.Version > AppInfo.Version, "valid newer GitHub release is recognized");
        check(UpdateChecker.Parse(Json("v14", "https://example.org/releases/tag/v14")) is null && UpdateChecker.Parse(Json("v14", "http://github.com/hierro1981/FM26SimpleEditor/releases/tag/v14")) is null, "release links are restricted to this HTTPS GitHub repository");
        check(UpdateChecker.Parse(Json("v14", AppInfo.RepositoryUrl + "/releases/tag/v14", pre: true)) is null && UpdateChecker.Parse(Json("v14", AppInfo.RepositoryUrl + "/releases/tag/v14", draft: true)) is null && UpdateChecker.Parse("{}") is null, "draft, prerelease and incomplete release payloads are ignored");
        using (var about = new AboutForm(_ => Task.FromResult<ReleaseUpdate?>(new(new Version(99, 0, 0), "v99", new Uri(AppInfo.RepositoryUrl + "/releases/tag/v99")))))
        {
            about.Show(); Application.DoEvents();
            All(about).OfType<Button>().Single(b => b.Text == L10n.Get("CheckUpdates")).PerformClick(); Application.DoEvents();
            check(All(about).OfType<Label>().Any(l => l.Text.Contains(AppInfo.Version.ToString(3))) && All(about).OfType<LinkLabel>().Any(l => l.Text == L10n.Get("OpenRelease") && l.Enabled), "about dialog shows assembly version and newer release link");
            about.Close();
        }
        using (var about = new AboutForm(_ => Task.FromException<ReleaseUpdate?>(new HttpRequestException("Offline"))))
        {
            about.Show(); Application.DoEvents();
            All(about).OfType<Button>().Single(b => b.Text == L10n.Get("CheckUpdates")).PerformClick(); Application.DoEvents();
            check(All(about).OfType<Label>().Any(l => l.Text == L10n.Get("UpdateFailed")) && All(about).OfType<Button>().Any(b => b.Text == L10n.Get("CheckUpdates") && b.Enabled), "offline update check remains retryable without blocking the app");
            about.Close();
        }
        L10n.SetLanguage("en");
        check(L10n.Backend("Compressione del database") == "Compressing the database" && L10n.Backend("Data di nascita non disponibile") == "Birth date unavailable", "progress and player warnings use English resources");
        check(L10n.Backend("Test.fm: Identita' non verificata univocamente (ID, nome e nascita)") == "Test.fm: Identity could not be uniquely verified (ID, name and birth date)", "history warning translation preserves filenames");
        L10n.SetLanguage("it");
    }
    private static void CheckDailyUpdates(Action<bool, string> check, string directory)
    {
        var today = new DateOnly(2026, 11, 17);
        var newer = new ReleaseUpdate(new Version(99, 0, 0), "v99", new Uri(AppInfo.RepositoryUrl + "/releases/tag/v99"));
        var current = new ReleaseUpdate(AppInfo.Version, "v" + AppInfo.Version, new Uri(AppInfo.RepositoryUrl + "/releases/tag/v" + AppInfo.Version));
        int requests = 0;
        ReleaseUpdate? Query(DateOnly date, Func<Task<ReleaseUpdate?>> response) =>
            new DailyUpdateCheck(directory, _ => { requests++; return response(); })
                .CheckAsync(date, CancellationToken.None).GetAwaiter().GetResult();
        check(Query(today, () => Task.FromResult<ReleaseUpdate?>(newer)) == newer && requests == 1, "first startup finds a newer release");
        var offline = () => Task.FromException<ReleaseUpdate?>(new HttpRequestException("Offline"));
        check(Query(today, offline) == newer && requests == 1, "same-day restarts reuse the release without a network request");
        check(Query(today.AddDays(1), offline) == newer && requests == 2, "offline startup preserves the known update");
        check(Query(today.AddDays(1), offline) == newer && requests == 2, "an offline attempt is not repeated on the same day");
        check(Query(today.AddDays(2), () => Task.FromResult<ReleaseUpdate?>(current)) is null && requests == 3, "a current release clears the notice");
        using var about = new AboutForm(_ => throw new InvalidOperationException("Opening About must not query"), knownUpdate: newer);
        about.Show(); Application.DoEvents();
        check(All(about).OfType<LinkLabel>().Any(l => l.Text == L10n.Get("OpenRelease") && l.Enabled), "About opens with the cached download link");
        about.Close();
    }

    private static void Ui(Action<bool, string> check, string directory)
    {
        L10n.SetLanguage("it");
        using var main = new MainForm("python", directory); main.Show(); Application.DoEvents();
        check(!All(main).OfType<ComboBox>().Any(c => c.Name == "LanguageSelector") && All(main).OfType<Button>().Any(b => b.Name == "OptionsButton"), "main toolbar exposes options instead of inline language selector");
        check(TextSearch.Contains("Daniel Hernández", "HERNANDEZ") && TextSearch.Contains("André", "andre") &&
            TextSearch.Contains("e\u0301", "é") && !TextSearch.Contains("Hernández", "Moreno"), "accent-insensitive name search");
        AppSettings.Save(directory, new AppSettings("it", 10, false));
        check(!AppSettings.Load(directory).ShowNotes, "compact notes option persists");
        void SetOptions(string language, int count = 10) => typeof(MainForm).GetMethod("ApplySettings", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(main, [new AppSettings(language, count)]);
        using (var dialog = new OptionsForm(new AppSettings("en", 23)))
        {
            var language = All(dialog).OfType<ComboBox>().Single(c => c.Name == "LanguageSelector");
            var count = All(dialog).OfType<NumericUpDown>().Single();
            check(language.SelectedIndex == 1 && count.Value == 23 && count.Minimum == 1 && count.Maximum == 100, "options dialog initializes both settings and bounds");
            var updates = All(dialog).OfType<CheckBox>().Single(c => c.Name == "CheckUpdatesOnStartup");
            check(updates.Checked, "automatic update checks are selected by default in Options");
            updates.Checked = false;
            check(!dialog.Settings.CheckUpdates, "the update checkbox controls the saved option");
            updates.Checked = true;
            language.SelectedIndex = 0; count.Value = 10;
            check(dialog.Settings == new AppSettings("it", 10) && AppSettings.Load(directory).Language == "it", "editing options alone does not write configuration");
        }
        var filters = All(main).OfType<SearchOptions>().Single();
        var age = All(filters).OfType<OptionalRangeFilter>().Single(c => c.Text == "Età (anni)");
        age.Controls[0].Controls.OfType<CheckBox>().Single().Checked = true;
        var request = filters.Request("test", null, null);
        var player = new PlayerDetail
        {
            Player = new PlayerRow { Uid = 99, Name = "Portiere", Team = "Contratto", Ca = 100, Pa = 150, Birth = "2000-01-01" },
            RawPa = 150, BirthEditable = true,
            Availability = new PlayerAvailability
            {
                Injuries = [new PlayerInjury("Test injury", 12, new DateTime(2028, 8, 2))],
                Suspensions = [new PlayerBan("competition", 32, null, null, new DateTime(2028, 7, 29))]
            },
            Attributes = [new EditableField { Index = 0, Key = "technique", Value = 75 }],
            Positions = [new EditableField { Index = 0, Key = "MC", Value = 20 }]
        };
        ((Dictionary<uint, PlayerRow>)typeof(MainForm).GetField("catalogByUid", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(main)!).Add(99, player.Player);
        typeof(MainForm).GetMethod("SetDetail", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(main, [player]);
        player.Attributes[0].Value = 80;
        SetOptions("en", 17); Application.DoEvents();
        check(SquadSelection.ResultLimit == 17 && AppSettings.Load(directory).RecommendationCount == 17, "options apply one shared recommendation limit and persist it");
        check(All(main).OfType<Label>().Single(l => l.Name == "PlayerInjuries").Text.Contains("expected return") &&
            All(main).OfType<Label>().Single(l => l.Name == "PlayerSuspensions").Text.Contains("Competition 32"),
            "player availability shows the dated injury and the ban scope in the current language");
        check(L10n.Language == "en" && AppSettings.Load(directory).Language == "en" && All(main).OfType<Button>().Any(b => b.Text == "Open save") && All(main).OfType<TabPage>().Any(t => t.Text == "1  Player search"), "language select updates interface and persists preference immediately");
        check(All(main).OfType<TabPage>().Any(t => t.Text == "Comparison (1)"), "comparison pool count tab caption changes language");
        check(player.Attributes[0].Value == 80 && player.Attributes[0].Label == "Technique" && All(main).OfType<Label>().Any(l => l.Text == "Portiere") && All(main).OfType<Label>().Any(l => l.Text == "Contratto") && All(main).OfType<Label>().Any(l => l.Text.StartsWith("Public ID:")), "language switch preserves unsaved values and player/team names while translating identity labels");
        check(All(main).OfType<CheckBox>().All(c => c.Text != "Etichette in italiano") && filters.Request("test", null, null).AgeMin == request.AgeMin, "language select replaces checkbox and preserves active filters");
        check(All(filters).OfType<GroupBox>().Any(g => g.Text == "Age (years)") && All(filters).OfType<ComboBox>().SelectMany(c => c.Items.Cast<object>()).Any(i => i.ToString() == "Expires within 6 months"), "filter captions and dropdown choices are localized");
        check(All(main).OfType<DataGridView>().Any(g => g.Columns.Cast<DataGridViewColumn>().Any(c => c.HeaderText == "Main position")) && All(main).OfType<TextBox>().Any(t => t.PlaceholderText == "Filter teams, e.g. tri"), "column headers and search placeholders are localized");
        check(All(main).OfType<HistoryPanel>().SelectMany(All).OfType<Button>().Any(b => b.Text == "Add saves…") && All(main).OfType<ComparisonPanel>().SelectMany(All).OfType<CheckBox>().Any(c => c.Text == "Show pitches"), "history and comparison static controls update together");
        SetOptions("it"); Application.DoEvents();
        check(AppSettings.Load(directory).Language == "it" && All(main).OfType<Button>().Any(b => b.Text == "Apri salvataggio") && age.Text == "Età (anni)", "language switch back restores Italian without clearing filters");
        All(main).OfType<TabControl>().First().SelectedIndex = 1; Application.DoEvents();
        var copies = All(main).OfType<CopyValueButton>().ToDictionary(b => b.Name);
        check(copies["CopyPlayerName"].Enabled && !copies["CopyPublicId"].Enabled && copies["CopyInternalId"].Enabled, "copy buttons respect missing public IDs");
        Clipboard.SetText("sentinel"); copies["CopyPlayerName"].PerformClick();
        check(Clipboard.GetText() == "Portiere", "copy name preserves the original player text");
        copies["CopyInternalId"].PerformClick();
        check(Clipboard.GetText() == "99", "copy internal ID writes only the full numeric ID");
        player.Player.Id = 4294967295;
        typeof(MainForm).GetMethod("UpdatePlayerIdentity", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(main, null);
        copies["CopyPublicId"].PerformClick();
        check(Clipboard.GetText() == "4294967295", "copy public ID preserves every digit without labels or formatting");
        player.Player.Name = "João 李"; copies["CopyPlayerName"].PerformClick();
        check(Clipboard.GetText() == "João 李", "copy name preserves Unicode characters");
        player.Attributes[0].Value = 75; main.Close();
        L10n.SetLanguage("en");
        using var startup = new RuntimeSetupForm();
        check(All(startup).OfType<Button>().Any(b => b.Text == "Install Python 3.13"), "startup preparation uses saved language before Python checks");
        using var englishMain = new MainForm("python", directory);
        check(All(englishMain).OfType<Button>().Any(b => b.Text == "Open save"), "English interface initializes without an intermediate Italian layout");
        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var setFormat=typeof(MainForm).GetMethod("SetFormat",flags)!;
        setFormat.Invoke(englishMain,[new OpenResult { Game="FM27",Build="27.9.0+future",Experimental=true,CanSave=true }]);
        typeof(MainForm).GetMethod("SetDetail",flags)!.Invoke(englishMain,[player]);
        var edition=All(englishMain).OfType<Label>().Single(l=>l.Name=="SaveEdition");
        var editPanel=(Panel)typeof(MainForm).GetField("editing",flags)!.GetValue(englishMain)!;
        var saveButton=(Button)typeof(MainForm).GetField("save",flags)!.GetValue(englishMain)!;
        var currentAbility=(NumericUpDown)typeof(MainForm).GetField("ca",flags)!.GetValue(englishMain)!;
        currentAbility.Value=101;
        check(edition.Text=="FM27" && editPanel.Enabled && saveButton.Enabled,
            "unverified FM27 builds show only the edition and can still save edits");
        setFormat.Invoke(englishMain,[new OpenResult { Game="FM27",Build="27.0.0+2493426",Experimental=false,CanSave=true }]);
        typeof(MainForm).GetMethod("SetDetail",flags)!.Invoke(englishMain,[player]);currentAbility.Value=101;
        check(editPanel.Enabled && saveButton.Enabled && edition.Text=="FM27","verified FM27 build enables copy editing without an experimental badge");
        setFormat.Invoke(englishMain,[new OpenResult { Game="FM26",Build="26.3.2+2329565",CanSave=true }]);
        check(edition.Text=="FM26","opening FM26 updates the game edition");
        void EditCommand(string name, params object[] args) => typeof(MainForm).GetMethod(name, flags)!.Invoke(englishMain, args);
        int Pending() => (int)typeof(MainForm).GetProperty("PendingCount", flags)!.GetValue(englishMain)!;
        EditCommand("CapturePlayerEdit");
        var secondPlayer = new PlayerDetail { Player = new PlayerRow { Uid = 100, Name = "Second", Ca = 90, Pa = 120 }, RawPa = 120 };
        EditCommand("SetDetail", secondPlayer);
        currentAbility.Value = 95;
        check(Pending() == 2 && saveButton.Enabled, "the current edit and another player's draft both count towards the batch");
        EditCommand("CapturePlayerEdit");
        EditCommand("SetDetail", player);
        EditCommand("RestorePlayerEdit");
        check(currentAbility.Value == 101 && Pending() == 2, "reopening the first player restores its draft without duplicating it");
        EditCommand("ResetEdits");
        check(currentAbility.Value == 100 && Pending() == 1 && saveButton.Enabled, "resetting the open player preserves the other draft");
        EditCommand("SetDetail", secondPlayer);
        EditCommand("RestorePlayerEdit");
        check(currentAbility.Value == 95 && Pending() == 1, "the other draft remains editable");
        L10n.SetLanguage("it");
    }
}
