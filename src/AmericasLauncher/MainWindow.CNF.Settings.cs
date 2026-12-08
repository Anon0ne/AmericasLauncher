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

    private Action<string> CnfWriter(string file, string section, string key, string? expected) => value =>
    {
        CnfIni.Save(file, section, key, value, expected);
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
        void Refresh()
        {
            var display = LarpCityDisplay.Read();
            panel.IsEnabled = display?.Active != false;
            panel.Opacity = panel.IsEnabled ? 1 : 0.55;
            status.Text = display switch
            {
                null => "Windows display information is unavailable. Manual HDR settings are available.",
                { Active: false, Supported: false } => $"{display.Name} does not support HDR in its current configuration.",
                { Active: false, Supported: true } => $"Turn on HDR in Windows Settings for {display.Name} to use HDR10.",
                { Active: false } => $"Windows HDR is off or unavailable on {display.Name}.",
                _ => $"{display.Name} · Windows HDR on" +
                    (display.PeakNits is int peak ? $" · Peak {peak} nits" : " · Peak brightness unavailable") +
                    (display.WhiteNits is int white ? $" · SDR white {white} nits" : "")
            };
        }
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
        AddField(panel, "Peak luminance (nits)", "200 to 10000. Leave blank to use the display's peak brightness.",
            hdr.PeakNits?.ToString() ?? "", v => Save(hdr with { PeakNits = OptionalNumber(v, 200, 10000) }));
        AddField(panel, "HUD paper white (nits)", "80 to 500. Leave blank to follow Windows SDR white. LarpCity defaults to 150 nits if unavailable.",
            hdr.PaperWhite?.ToString() ?? "", v => Save(hdr with { PaperWhite = OptionalNumber(v, 80, 500) }));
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
        if (!File.Exists(file)) return false;
        var rows = ReadCnfRows(file);
        var rate = rows.LastOrDefault(r => r.Key == "frame_rate" && r.Section == "");
        var budget = rows.LastOrDefault(r => r.Key == "stream_budget" && r.Section == "");
        if (rate != null)
            AddChoice(tabs.For(rate.Key), LarpCitySettings.Choice(rate.Key, "Frame-rate cap", "The Series S and X scripts take their frame-rate cap from options.ini.", "30", "40", "60"),
                rate.Value, CnfWriter(file, "", rate.Key, rate.Value));
        if (budget != null)
        {
            var save = CnfWriter(file, "", budget.Key, budget.Value);
            AddField(tabs.For(budget.Key), "Streaming budget (MB)", "Use default or set a budget for textures and geometry.", budget.Value, v =>
            {
                if (v.Length == 0 || v == "default") save("default");
                else save(OptionalNumber(v, 1, 1048576)!.Value.ToString(CultureInfo.InvariantCulture));
            }, ["default", "2000", "3000", "4000", "5000", "6000"]);
        }
        return rate != null;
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
        foreach (var group in active.Concat(samples).GroupBy(r => r.Key, StringComparer.OrdinalIgnoreCase))
        {
            // F10 switches profiles by rewriting the whole binding map. Changing only its name is ineffective.
            if (group.Key.Equals("profile", StringComparison.OrdinalIgnoreCase)) continue;
            var saved = active.LastOrDefault(r => r.Key.Equals(group.Key, StringComparison.OrdinalIgnoreCase));
            var sample = samples.LastOrDefault(r => r.Key.Equals(group.Key, StringComparison.OrdinalIgnoreCase));
            var save = CnfWriter(controls, saved?.Section ?? "", saved?.Key ?? group.Key, saved?.Value);
            var label = group.Key.Replace('_', ' ');
            var hint = $"controls.ini ({group.Key}). Example: {sample?.Value ?? saved?.Value}";
            AddField(tabs.For(group.Key, "bindings"), label, hint, saved?.Value ?? "", v =>
            {
                if (v.Length == 0) throw new ArgumentException("Enter a binding or value. Use none to clear a binding.");
                save(v);
            });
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
    private static bool CnfGameRunning(string folder)
    {
        var bin = Path.Combine(folder, "bin") + Path.DirectorySeparatorChar;
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("larp"))
        {
            try
            {
                if (process.MainModule?.FileName is string file && file.StartsWith(bin, StringComparison.OrdinalIgnoreCase))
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
    private void WatchCnfGameExit(string folder, CancellationToken token)
    {
        _ = Task.Run(async () =>
        {
            var seen = false;
            try
            {
                while (!token.IsCancellationRequested)
                {
                    await Task.Delay(2000, token);
                    if (CnfGameRunning(folder)) seen = true;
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
