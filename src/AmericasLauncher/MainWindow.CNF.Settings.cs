// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AmericasLauncher.Controls;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

public partial class MainWindow
{
    private void CnfSettings_Expanded(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, e.OriginalSource)) LoadCnfSettings();
    }

    private string? CnfTitleFolder()
    {
        var data = Path.Combine(CnfFolderPath, "data");
        var saves = FindSavesFolderIn(data);
        if (saves != null) return Path.GetDirectoryName(saves);
        if (!Directory.Exists(data)) return null;
        // A first run can write settings.ini before a save exists. Avoid guessing between titles.
        var candidates = Directory.EnumerateDirectories(data)
            .Where(dir => File.Exists(Path.Combine(dir, "settings.ini"))).Take(2).ToList();
        return candidates.Count == 1 ? candidates[0] : null;
    }

    private void LoadCnfSettings()
    {
        if (CnfSettingsStatusText == null) return;
        CnfPicturePanel.Children.Clear();
        CnfOtherPanel.Children.Clear();
        var selectedTab = (CnfRunnerSettings.SelectedItem as TabItem)?.Tag as string;
        CnfRunnerSettings.Items.Clear();
        CnfRunnerSettings.Visibility = Visibility.Collapsed;
        CnfOtherExpander.Visibility = Visibility.Collapsed;
        try
        {
            var title = CnfTitleFolder();
            var file = title == null ? null : Path.Combine(title, "settings.ini");
            var community = CnfActive == CnfRunner.Community;
            var canEdit = file != null && (!community || File.Exists(file));
            CnfSettingsStatusText.Text = canEdit ? "The game reads these changes at its next start. Title settings: " + file
                : "Start the game once to generate its title settings.";
            var tabs = community ? new LarpCitySettingsTabs() : null;
            var packageSetsRate = false;
            if (tabs != null)
            {
                AddHdrSettings(tabs);
                AddShaderHeap(tabs);
                packageSetsRate = AddLarpCityPackageSettings(tabs);
                if (canEdit) AddLarpCityInputAndMenu(title!, tabs);
            }
            if (canEdit) AddTitleSettings(file!, tabs, packageSetsRate);
            if (tabs != null)
            {
                tabs.Render(CnfRunnerSettings, selectedTab);
                CnfRunnerSettings.Visibility = Visibility.Visible;
            }
            CnfOtherExpander.Visibility = CnfOtherPanel.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CnfSettingsStatusText.Text = "Could not read settings: " + ex.Message;
        }
        Localizer.Apply(CnfPicturePanel);
        Localizer.Apply(CnfRunnerSettings);
        Localizer.Apply(CnfOtherPanel);
    }

    private void AddTitleSettings(string file, LarpCitySettingsTabs? tabs, bool packageSetsRate)
    {
        var rows = ReadCnfRows(file);
        var legacy = CnfSettings.Picture.Select(s => ("picture", s)).Concat(CnfSettings.Untested.Select(s => ("untested", s)));
        var definitions = legacy.ToDictionary(pair => (pair.Item1, pair.s.Key), pair => pair.s);
        if (tabs != null && rows.Any(r => r.Setting != null))
        {
            // The installed title's annotated entries supply both the vocabulary and the choices.
            // A known entry whose comments were removed can still use its legacy definition.
            definitions.Clear();
            var fallback = legacy.ToDictionary(pair => (pair.Item1, pair.s.Key), pair => pair.s);
            foreach (var row in rows)
            {
                var id = (row.Section, row.Key);
                var definition = row.Setting ?? definitions.GetValueOrDefault(id) ?? fallback.GetValueOrDefault(id);
                if (definition != null) definitions[id] = definition;
            }
        }

        foreach (var ((section, key), setting) in definitions)
        {
            if (packageSetsRate && key == "frame_rate") continue;
            var panel = tabs?.For(key, section) ?? (section == "picture" ? CnfPicturePanel : CnfOtherPanel);
            var stored = rows.LastOrDefault(r => r.Section == section && r.Key == key)?.Value;
            var save = CnfWriter(file, section, key, stored);
            if (section == "layer" && key == "pipeline_cache_dir")
                AddField(panel, setting.Label, setting.Hint, stored ?? "default", v => save(v.Length == 0 ? "default" : v));
            else
                AddChoice(panel, setting, stored, save);
        }
    }

    private static List<CnfIni.Row> ReadCnfRows(string file)
    {
        try { return CnfIni.Rows(File.ReadAllText(file)).ToList(); }
        catch (FileNotFoundException) { return []; }
    }

    private Action<string> CnfWriter(string file, string section, string key, string? expected, StringComparison keyComparison = StringComparison.Ordinal) => value =>
    {
        CnfIni.Save(file, section, key, value, expected, keyComparison);
        expected = value;
    };

    private void AddHdrSettings(LarpCitySettingsTabs tabs)
    {
        var status = new TextBlock { Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        var panel = new WrapPanel();
        var group = new StackPanel();
        group.Children.Add(status);
        group.Children.Add(panel);
        tabs.For("hdr").Children.Add(group);
        var hdr = _config.CommunityHdr ?? new LarpCityHdr();
        void Save(LarpCityHdr next)
        {
            var previous = _config.CommunityHdr;
            _config.CommunityHdr = next;
            try { _configService.Save(_config); }
            catch { _config.CommunityHdr = previous; throw; }
            hdr = next;
        }
        AddChoice(panel, LarpCitySettings.Choice("hdr", "HDR10 output", "Turn on Windows HDR first. Applies at the next launch.", "Runner default", "Enable HDR10"),
            hdr.Enable ? "Enable HDR10" : "Runner default", v => Save(hdr with { Enable = v == "Enable HDR10" }));
        var pickerRow = CnfLabel(tabs.For("monitor"), "Game monitor", "Move the game window to this display after launch and use its HDR brightness values.");
        var picker = new ComboBox { Width = 260, HorizontalAlignment = HorizontalAlignment.Left, SelectedValuePath = "Tag" };
        if (TryFindResource("ModernComboBox") is Style pickerStyle) picker.Style = pickerStyle;
        pickerRow.Children.Add(picker);
        var updating = false;
        var peakField = NitsField("Peak luminance (nits)", 200, 10000, () => hdr.PeakNits, n => Save(hdr with { PeakNits = n }));
        var whiteField = NitsField("HUD paper white (nits)", 80, 500, () => hdr.PaperWhite, n => Save(hdr with { PaperWhite = n }));

        Action<int?, bool> NitsField(string label, int min, int max, Func<int?> manual, Action<int?> store)
        {
            var row = CnfLabel(panel, label, $"Windows fills this value automatically. Save a value from {min} to {max} to override it.");
            var line = new DockPanel();
            var box = new TextBox { Padding = new Thickness(8, 4, 8, 4), VerticalContentAlignment = VerticalAlignment.Center };
            var save = new Button { Content = "Save" };
            var auto = new Button { Content = "Auto", ToolTip = "Use the current display value" };
            foreach (var button in new[] { auto, save })
            {
                button.Margin = new Thickness(4, 0, 0, 0);
                button.Padding = new Thickness(7, 2, 7, 2);
                DockPanel.SetDock(button, Dock.Right);
                line.Children.Add(button);
            }
            line.Children.Add(box);
            row.Children.Add(line);
            string lastShown = "";
            int? detected = null;
            void Show(int? value, bool force)
            {
                detected = value.HasValue ? Math.Clamp(value.Value, min, max) : null;
                if (force || box.Text == lastShown)
                    box.Text = lastShown = (manual() ?? detected)?.ToString(CultureInfo.InvariantCulture) ?? "";
            }
            save.Click += (_, _) => { if (TryCnfSave(() => store(OptionalNumber(box.Text.Trim(), min, max)))) Show(detected, true); };
            auto.Click += (_, _) => { if (TryCnfSave(() => store(null))) Show(detected, true); };
            return Show;
        }

        void Refresh(bool changedMonitor = false)
        {
            var displays = LarpCityDisplay.Connected();
            var display = LarpCityDisplay.Select(displays, hdr.MonitorId);
            var runner = displays.Find(d => d.DefaultOutput);
            var choices = displays.Select(d => new ComboBoxItem
            {
                Tag = d.Id,
                Content = displays.Count(other => other.Name == d.Name) > 1 ? $"{d.Name} ({d.Device})" : d.Name
            }).ToList();
            choices.Insert(0, new ComboBoxItem { Tag = "", Content = "Runner default" });
            var missing = hdr.MonitorId != null && displays.All(d => !string.Equals(d.Id, hdr.MonitorId, StringComparison.OrdinalIgnoreCase));
            if (missing) choices.Add(new ComboBoxItem { Tag = hdr.MonitorId, Content = "Disconnected monitor (using runner default)" });
            updating = true;
            try
            {
                // Replacing the selected item during SelectionChanged can clear the closed picker's label.
                if (!picker.Items.Cast<ComboBoxItem>().Select(i => (i.Tag, i.Content))
                    .SequenceEqual(choices.Select(i => (i.Tag, i.Content))))
                    picker.ItemsSource = choices;
                picker.SelectedValue = hdr.MonitorId ?? "";
            }
            finally { updating = false; }
            panel.IsEnabled = display?.Active != false && runner?.Active != false;
            panel.Opacity = panel.IsEnabled ? 1 : 0.55;
            peakField(display?.PeakNits, changedMonitor);
            whiteField(display?.WhiteNits ?? (display?.Active == true ? 150 : null), changedMonitor);
            status.Text = display switch
            {
                null => "Windows display information is unavailable. Manual HDR settings are available.",
                { Active: false, Supported: false } => $"{display.Name} does not support HDR in its current configuration.",
                { Active: false } => $"Windows HDR is off or unavailable on {display.Name}.",
                _ when runner?.Active == false => $"LarpCity also requires Windows HDR on its first output ({runner.Name}).",
                _ => $"{display.Name} \u00b7 Windows HDR on" +
                    (display.PeakNits is int peak ? $" \u00b7 Windows peak {peak} nits" : " \u00b7 Windows peak unavailable") +
                    (display.WhiteNits is int white ? $" \u00b7 SDR white {white} nits" : "")
            };
        }
        picker.SelectionChanged += (_, _) =>
        {
            if (updating || picker.SelectedValue is not string id || id == (hdr.MonitorId ?? "")) return;
            var saved = TryCnfSave(() => Save(hdr with { MonitorId = id.Length == 0 ? null : id }));
            Refresh(saved);
        };
        void DisplayChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(() => { if (group.IsLoaded) Refresh(); });
        group.Loaded += (_, _) =>
        {
            Refresh();
            Activated += DisplayChanged;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayChanged;
        };
        group.Unloaded += (_, _) =>
        {
            Activated -= DisplayChanged;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged;
        };

    }

    private static int? OptionalNumber(string value, int min, int max)
    {
        if (value == "") return null;
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= min && n <= max) return n;
        throw new ArgumentException($"Enter a whole number from {min} to {max}.");
    }

    private bool AddLarpCityPackageSettings(LarpCitySettingsTabs tabs)
    {
        var file = Path.Combine(CnfFolderPath, "options.ini");
        if (!File.Exists(file))
        {
            // Older Community packages may launch without the options.ini mechanism.
            var script = Path.Combine(CnfFolderPath, "bin", "launch.ps1");
            if (!File.Exists(script) || !File.ReadLines(script).Any(line => line.Contains("options.ini", StringComparison.OrdinalIgnoreCase)))
                return false;
        }
        var rows = ReadCnfRows(file);
        var rate = rows.LastOrDefault(r => r.Section == "" && r.Key.Equals("frame_rate", StringComparison.OrdinalIgnoreCase));
        var budget = rows.LastOrDefault(r => r.Section == "" && r.Key.Equals("stream_budget", StringComparison.OrdinalIgnoreCase));
        AddChoice(tabs.For("frame_rate"), LarpCitySettings.Choice("frame_rate", "Frame-rate cap", "The Series S and X scripts take their frame-rate cap from options.ini.", "30", "40", "60"),
            rate?.Value ?? "60", CnfWriter(file, "", "frame_rate", rate?.Value, StringComparison.OrdinalIgnoreCase));
        var save = CnfWriter(file, "", "stream_budget", budget?.Value, StringComparison.OrdinalIgnoreCase);
        AddField(tabs.For("stream_budget"), "Streaming budget (MB)", "Use default or set a budget for textures and geometry.", budget?.Value.ToLowerInvariant() ?? "default", v =>
        {
            if (v.Length == 0 || v.Equals("default", StringComparison.OrdinalIgnoreCase)) save("default");
            else save(OptionalNumber(v, 1, 1048576)!.Value.ToString(CultureInfo.InvariantCulture));
        }, ["default", "2000", "3000", "4000", "5000", "6000"]);
        return true;
    }

    private void AddLarpCityInputAndMenu(string title, LarpCitySettingsTabs tabs)
    {
        var file = Path.Combine(title, "menu_style.ini");
        var rows = ReadCnfRows(file);
        foreach (var setting in LarpCitySettings.Menu)
        {
            var stored = rows.LastOrDefault(r => r.Key == setting.Key)?.Value;
            AddChoice(tabs.For(setting.Key), setting, stored, CnfWriter(file, "", setting.Key, stored));
        }
        var card = rows.LastOrDefault(r => r.Key == "card_budget")?.Value;
        var saveBudget = CnfWriter(file, "", "card_budget", card);
        AddField(tabs.For("card_budget"), "GPU memory budget (MiB)", "1 to 1048576. Leave blank for the system budget.", string.IsNullOrEmpty(card) ? "default" : card,
            v => saveBudget(v == "default" ? "" : OptionalNumber(v, 1, 1048576)?.ToString(CultureInfo.InvariantCulture) ?? ""),
            ["default", "4096", "6144", "8192", "10240", "12288"]);

        // Use the package's active controls file and its example. New bindings in a later package appear automatically.
        var rootControls = Path.Combine(CnfFolderPath, "controls.ini");
        var controls = new[] { rootControls, Path.Combine(CnfFolderPath, "data", "7952987A", "controls.ini"),
            Path.Combine(CnfFolderPath, "bin", "controls.ini"), Path.Combine(title, "controls.ini") }.FirstOrDefault(File.Exists);
        var example = Path.Combine(CnfFolderPath, "controls.example.ini");
        if (controls == null && !File.Exists(example)) return;
        if (controls == null)
        {
            var create = new Button { Content = "Customize controls", ToolTip = "Copy the installed controls.example.ini to controls.ini." };
            create.Click += (_, _) =>
            {
                if (TryCnfSave(() => File.Copy(example, rootControls, overwrite: false))) LoadCnfSettings();
            };
            tabs.For("customize", "bindings").Children.Add(create);
            return;
        }
        var active = ReadCnfRows(controls);
        var samples = ReadCnfRows(example);
        var bindingKeys = samples.Where(r => !LarpCitySettings.IsControlSwitch(r.Key) && r.Key != "profile" &&
            LarpCitySettings.ControlNumbers(r.Key) == null && LarpCitySettings.HasBindingExample(r.Value))
            .Select(r => r.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var keyChoices = samples.Concat(active).Where(r => bindingKeys.Contains(r.Key))
            .SelectMany(r => r.Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Append("none").Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var group in active.Concat(samples).GroupBy(r => r.Key, StringComparer.OrdinalIgnoreCase))
        {
            // F10 switches profiles by rewriting the whole binding map. Changing only its name is ineffective.
            if (group.Key.Equals("profile", StringComparison.OrdinalIgnoreCase)) continue;
            var saved = active.LastOrDefault(r => r.Key.Equals(group.Key, StringComparison.OrdinalIgnoreCase));
            var sample = samples.LastOrDefault(r => r.Key.Equals(group.Key, StringComparison.OrdinalIgnoreCase));
            var save = CnfWriter(controls, saved?.Section ?? "", saved?.Key ?? group.Key, saved?.Value);
            var label = group.Key.Replace('_', ' ');
            var hint = $"controls.ini ({group.Key}). Example: {sample?.Value ?? saved?.Value}";
            var key = group.Key.ToLowerInvariant();
            var target = tabs.For(key, "bindings");
            if (LarpCitySettings.IsControlSwitch(key))
            {
                (string, string)[] states = key == "vehicle_auto_center"
                    ? [("", "Runner default"), ("1", "On"), ("auto", "Auto"), ("0", "Off")]
                    : [("", "Runner default"), ("0", "Off"), ("1", "On")];
                AddChoice(target, new(key, label, hint, states), LarpCitySettings.ControlSwitchValue(key, saved?.Value), save);
                continue;
            }
            var numbers = LarpCitySettings.ControlNumbers(key);
            AddField(target, label, hint, saved?.Value ?? "", v =>
            {
                if (numbers is { } range && (!float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
                    || !float.IsFinite(n) || n < range.Min || n > range.Max))
                    throw new ArgumentException($"Enter a valid {label} value (for example {range.Presets[0]}).");
                if (v.Length == 0) throw new ArgumentException("Enter a binding or value. Use none to clear a binding.");
                save(v);
            }, numbers?.Presets ?? (bindingKeys.Contains(key) ? keyChoices : null));
        }
    }

    private static StackPanel CnfLabel(Panel parent, string label, string hint)
    {
        var row = new StackPanel { Width = 270, Margin = new Thickness(0, 0, 24, 12), ToolTip = hint };
        row.Children.Add(new TextBlock { Text = label.ToUpperInvariant(), FontSize = 11.5, FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
        parent.Children.Add(row);
        return row;
    }

    private void AddChoice(Panel parent, CnfSetting setting, string? stored, Action<string> save)
    {
        var row = CnfLabel(parent, setting.Label, setting.Hint);
        var combo = new ComboBox { Width = 260, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = setting.Hint };
        if (TryFindResource("ModernComboBox") is Style style) combo.Style = style;
        var selected = stored ?? setting.Default;
        foreach (var (value, text) in setting.Values)
            combo.Items.Add(new ComboBoxItem { Tag = value, Content = text });
        if (!setting.Values.Any(v => v.Value == selected))
            combo.Items.Add(new ComboBoxItem { Tag = selected, Content = selected });
        combo.SelectedItem = combo.Items.Cast<ComboBoxItem>().First(i => Equals(i.Tag, selected));
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is ComboBoxItem { Tag: string value } && value != selected)
            {
                if (TryCnfSave(() => save(value))) selected = value;
                else combo.SelectedItem = combo.Items.Cast<ComboBoxItem>().First(i => Equals(i.Tag, selected));
            }
        };
        row.Children.Add(combo);
    }

    private void AddField(Panel parent, string label, string hint, string value, Action<string> save, string[]? presets = null)
    {
        var row = CnfLabel(parent, label, hint);
        var line = new DockPanel();
        var button = new Button { Content = "Save", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(7, 2, 7, 2) };
        DockPanel.SetDock(button, Dock.Right);
        line.Children.Add(button);
        if (presets == null)
        {
            var box = new TextBox { Text = value };
            line.Children.Add(box);
            button.Click += (_, _) => TryCnfSave(() => save(box.Text.Trim()));
        }
        else
        {
            var picker = new ComboBox { IsEditable = true, IsTextSearchEnabled = false, ItemsSource = presets, Text = value };
            line.Children.Add(picker);
            button.Click += (_, _) => TryCnfSave(() => save(picker.Text.Trim()));
        }
        row.Children.Add(line);
    }

    private bool TryCnfSave(Action save)
    {
        try
        {
            save();
            CnfSettingsStatusText.Text = "Saved.";
            return true;
        }
        catch (Exception ex)
        {
            CnfSettingsStatusText.Text = ex.Message;
            return false;
        }
    }

    /// <summary>True while a larp.exe from the runner's bin folder is running. Unreadable processes count as running.</summary>
    private static bool CnfGameRunning(string folder, DateTime launched, ref LarpCityDisplay? destination)
    {
        var bin = Path.Combine(folder, "bin") + Path.DirectorySeparatorChar;
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("larp"))
        {
            try
            {
                if (process.MainModule?.FileName is not string file || !file.Equals(Path.Combine(bin, "larp.exe"), StringComparison.OrdinalIgnoreCase))
                    continue;
                if (destination != null && process.StartTime.ToUniversalTime() >= launched && process.MainWindowHandle != IntPtr.Zero
                    && destination.PlaceWindow(process.MainWindowHandle)) destination = null;
                return true;
            }
            catch (Exception)
            {
                return true;
            }
            finally
            {
                process.Dispose();
            }
        }
        return false;
    }

    /// <summary>
    /// Community CNF-Larp and Larp-AMD: watches the game process after Play. When the game that was seen running has closed,
    /// settings.ini is read again and the page shows what it holds. Stops when the token is cancelled.
    /// </summary>
    private void WatchCnfGameExit(string folder, CancellationToken token, LarpCityDisplay? destination)
    {
        var launched = DateTime.UtcNow;
        _ = Task.Run(async () =>
        {
            var seen = false;
            try
            {
                while (!token.IsCancellationRequested)
                {
                    await Task.Delay(destination == null ? 2000 : 500, token);
                    if (CnfGameRunning(folder, launched, ref destination)) seen = true;
                    else if (seen)
                    {
                        await Dispatcher.InvokeAsync(LoadCnfSettings);
                        return;
                    }
                }
            }
            catch (OperationCanceledException) { }
        });
    }

}
