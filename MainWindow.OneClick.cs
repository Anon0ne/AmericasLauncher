// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>
/// v1.9.6: custom runner names (pencil on the card), Home > 1-Click-Play (setup, Check Update / Update, Build, Play)
/// and the pop-up ("overlay") that the setup, Change Settings and Rename use.
/// The settings panels of the Nvidia page, of Settings > Recommended Settings &amp; Launch Options and of
/// Settings > Custom Runners are the same controls as before: while the pop-up is open they are moved into it,
/// and moved back when it closes, so their logic does not change.
/// </summary>
public partial class MainWindow
{
    // ---- Pop-up (overlay) ------------------------------------------------------------------------------------------

    private Func<bool>? _overlaySave;      // runs on Save; false keeps the pop-up open
    private Action? _overlayClosed;        // puts moved panels back
    private Action? _overlaySaved;         // runs after a successful Save, once the pop-up is closed

    private void ShowOverlay(string title, string subtitle, FrameworkElement content, string? saveText,
        Func<bool>? onSave, Action? onClosed, Action? onSaved)
    {
        SetupTitleText.Text = title;
        SetupSubtitleText.Text = subtitle;
        SetupSubtitleText.Visibility = string.IsNullOrWhiteSpace(subtitle) ? Visibility.Collapsed : Visibility.Visible;
        SetupContentHost.Content = content;
        SetupSaveButton.Content = saveText ?? "Save";
        SetupSaveButton.Visibility = saveText == null ? Visibility.Collapsed : Visibility.Visible;
        _overlaySave = onSave;
        _overlayClosed = onClosed;
        _overlaySaved = onSaved;
        SetupCard.MaxHeight = Math.Max(320, ActualHeight - 100);
        SetupOverlay.Visibility = Visibility.Visible;
    }

    private void CloseOverlay()
    {
        SetupOverlay.Visibility = Visibility.Collapsed;
        SetupContentHost.Content = null;          // detach first, then the owner can take its panel back
        var closed = _overlayClosed;
        _overlayClosed = null;
        _overlaySave = null;
        _overlaySaved = null;
        closed?.Invoke();
    }

    private void SetupSave_Click(object sender, RoutedEventArgs e)
    {
        if (SetupOverlay.Visibility != Visibility.Visible) return;
        if (_overlaySave != null && !_overlaySave()) return;
        var saved = _overlaySaved;
        CloseOverlay();
        saved?.Invoke();
    }

    private void SetupCancel_Click(object sender, RoutedEventArgs e) => CloseOverlay();

    private void SetupOverlay_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        CloseOverlay();
    }

    // ---- Custom runner names ---------------------------------------------------------------------------------------

    private readonly Dictionary<string, string> _customDefaultNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gives the three custom runners the names the user chose (the json names stay as the defaults).</summary>
    private void ApplyCustomNames()
    {
        foreach (var id in CustomIds)
        {
            var profile = _profiles.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
            if (profile == null) continue;
            _customDefaultNames[id] = profile.Name;
            if (_config.CustomNames.TryGetValue(id, out var name) && !string.IsNullOrWhiteSpace(name))
                profile.Name = name;
        }
    }

    /// <summary>The pencil on a custom runner card.</summary>
    private void RenameRunner_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: RunnerProfile profile }) return;
        e.Handled = true;
        if (!IsCustomId(profile.Id)) return;

        var box = new TextBox { Text = profile.Name, MaxLength = 32, FontSize = 14, HorizontalAlignment = HorizontalAlignment.Stretch };
        if (TryFindResource("ModernTextBox") is Style boxStyle) box.Style = boxStyle;
        box.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter) return;
            args.Handled = true;
            SetupSave_Click(this, new RoutedEventArgs());
        };

        var label = new TextBlock { Text = "NAME" };
        if (TryFindResource("FieldLabel") is Style labelStyle) label.Style = labelStyle;
        var hint = new TextBlock
        {
            Text = "Leave it empty to go back to the default name.",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
            Margin = new Thickness(0, 8, 0, 0)
        };
        var panel = new StackPanel { MinWidth = 420 };
        panel.Children.Add(label);
        panel.Children.Add(box);
        panel.Children.Add(hint);

        ShowOverlay("Rename runner", "", panel, "Save",
            onSave: () =>
            {
                var name = box.Text.Trim();
                var fallback = _customDefaultNames.TryGetValue(profile.Id, out var d) ? d : profile.Name;
                if (name.Length == 0) name = fallback;
                profile.Name = name;
                if (string.Equals(name, fallback, StringComparison.Ordinal)) _config.CustomNames.Remove(profile.Id);
                else _config.CustomNames[profile.Id] = name;
                _configService.Save(_config);
                UpdateRecommendedText();
                UpdateOneClickState();
                return true;
            },
            onClosed: null, onSaved: null);

        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { box.Focus(); box.SelectAll(); });
    }

    // ---- 1-Click-Play: state ---------------------------------------------------------------------------------------

    private bool _oneClickUpdateReady;   // true: the first button says "Update" (a newer release, or nothing downloaded yet)
    private bool _oneClickLive;          // while true, the log lines of an update / build are shown on the card

    private RunnerProfile? OneClickProfile =>
        string.IsNullOrWhiteSpace(_config.OneClickRunnerId)
            ? null
            : _profiles.FirstOrDefault(p => string.Equals(p.Id, _config.OneClickRunnerId, StringComparison.OrdinalIgnoreCase));

    private void SelectRunner(RunnerProfile profile)
    {
        if (_launchProfiles.Contains(profile) && !ReferenceEquals(RunnerBox.SelectedItem, profile))
            RunnerBox.SelectedItem = profile;
    }

    private void SetOneClickStatus(string text, Brush color)
    {
        OneClickStatusText.Text = text;
        OneClickStatusText.Foreground = color;
    }

    /// <summary>Normal log, plus the latest line on the 1-Click-Play card while an update or build runs.</summary>
    private void OneClickLog(string line)
    {
        Log(line);
        var text = TerminalText.StripControlSequences(line).Trim();
        if (text.Length == 0) return;
        if (text.Length > 160) text = text[..160] + "...";
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (_oneClickLive) SetOneClickStatus(text, Brushes.LightSlateGray);
        });
    }

    private void UpdateOneClickState()
    {
        if (OneClickPlayButton == null || Progress == null) return;

        var profile = OneClickProfile;
        var has = profile != null;
        var nvidia = profile != null && IsNvidiaProfile(profile);
        var gameRunning = _launchCts != null || _nvidiaRunning;
        var busy = (Progress.IsIndeterminate && _launchCts == null) || _nvidiaBusy;
        var missingUrl = profile != null && IsMissingCustomUrl(profile);
        var idle = has && !busy && !gameRunning && !missingUrl;

        if (profile == null)
            OneClickSummaryText.Text = "No setup yet. Click \"Set up now\" and choose a runner.";
        else if (missingUrl)
            OneClickSummaryText.Text = $"Setup: {profile.Name}. Its GitHub URL is not set: open the gear > Change Settings.";
        else if (nvidia)
            OneClickSummaryText.Text = $"Setup: {profile.Name}. It uses a ready-made victory.exe, so there is nothing to build.";
        else
            OneClickSummaryText.Text = $"Setup: {profile.Name}";

        OneClickSetupButton.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
        OneClickChangeSettingsButton.IsEnabled = has;
        OneClickDeleteSetupButton.IsEnabled = has;

        OneClickUpdateButton.Content = _oneClickUpdateReady ? "Update" : "Check Update";
        OneClickUpdateButton.IsEnabled = idle;

        OneClickBuildButton.IsEnabled = idle && !nvidia && RunnerService.HasSource(profile!);
        OneClickBuildButton.ToolTip = nvidia ? "Not needed: Nvidia - VIctory uses a ready-made victory.exe." : null;

        var installed = profile != null && (nvidia ? NvidiaInstalled : _runners.IsInstalled(profile));
        OneClickPlayButton.Content = gameRunning ? "■  Stop" : "▶  Play";
        OneClickPlayButton.IsEnabled = gameRunning || (idle && installed);
    }

    // ---- 1-Click-Play: gear menu and setup -------------------------------------------------------------------------

    private void OneClickGear_Click(object sender, RoutedEventArgs e) => OneClickMenu.IsOpen = true;

    private void OneClickChangeSettings_Click(object sender, RoutedEventArgs e)
    {
        OneClickMenu.IsOpen = false;
        if (OneClickProfile is not { } profile) return;
        OpenSetupSettings(profile, completeSetup: false);
    }

    private void OneClickNewSetup_Click(object sender, RoutedEventArgs e)
    {
        OneClickMenu.IsOpen = false;
        StartNewSetup();
    }

    private void OneClickSetup_Click(object sender, RoutedEventArgs e) => StartNewSetup();

    private void OneClickDeleteSetup_Click(object sender, RoutedEventArgs e)
    {
        OneClickMenu.IsOpen = false;
        if (OneClickProfile is not { } profile) return;
        var answer = MessageBox.Show(this,
            $"Delete the 1-Click-Play setup ({profile.Name})?\n\nThe runner stays installed. You can remove it in Settings > Storage & Cache.",
            "Delete Setup", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;

        _config.OneClickRunnerId = "";
        _oneClickUpdateReady = false;
        _configService.Save(_config);
        SetOneClickStatus("Setup deleted.", Brushes.LightSlateGray);
        UpdateOneClickState();
    }

    /// <summary>Step 1: choose the runner. Step 2 (OpenSetupSettings): its settings, in a pop-up.</summary>
    private void StartNewSetup()
    {
        if (OneClickProfile is { } current)
        {
            var answer = MessageBox.Show(this, $"Replace the current setup ({current.Name}) with a new one?",
                "New Setup", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;
        }

        var grey = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));
        var panel = new StackPanel { MinWidth = 460 };
        panel.Children.Add(new TextBlock
        {
            Text = "Choose the runner you want to play with.",
            FontSize = 13,
            Foreground = grey,
            Margin = new Thickness(0, 0, 0, 12)
        });

        foreach (var profile in _profiles)
        {
            var text = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
            text.Children.Add(new TextBlock { Text = profile.Name, FontWeight = FontWeights.Bold, FontSize = 14 });
            if (!string.IsNullOrWhiteSpace(profile.Notes))
                text.Children.Add(new TextBlock { Text = profile.Notes, FontSize = 11.5, Foreground = grey, Margin = new Thickness(0, 2, 0, 0) });

            var button = new Button
            {
                Content = text,
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(16, 10),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            if (TryFindResource("SecondaryButton") is Style buttonStyle) button.Style = buttonStyle;
            var chosen = profile;
            button.Click += (_, _) =>
            {
                CloseOverlay();
                OpenSetupSettings(chosen, completeSetup: true);
            };
            panel.Children.Add(button);
        }

        ShowOverlay("New Setup", "Step 1 of 2: choose a runner", panel, null, null, null, null);
    }

    private void OpenSetupSettings(RunnerProfile profile, bool completeSetup)
    {
        var title = completeSetup ? "New Setup" : "Change Settings";
        var subtitle = (completeSetup ? "Step 2 of 2: " : "") + profile.Name;
        Action? saved = completeSetup ? () => CompleteSetup(profile) : null;

        if (IsNvidiaProfile(profile)) OpenNvidiaOverlay(title, subtitle, saved);
        else if (IsCustomId(profile.Id)) OpenCustomOverlay(profile, title, subtitle, saved);
        else OpenRunnerOverlay(profile, title, subtitle, saved);
    }

    private void CompleteSetup(RunnerProfile profile)
    {
        _config.OneClickRunnerId = profile.Id;
        _oneClickUpdateReady = false;
        _configService.Save(_config);
        SetOneClickStatus($"Setup saved. Click Check Update to get {profile.Name}.", Brushes.LimeGreen);
        UpdateOneClickState();
    }

    /// <summary>Nvidia - VIctory Based: the DLSS settings of the Nvidia page, as they are there.</summary>
    private void OpenNvidiaOverlay(string title, string subtitle, Action? saved)
    {
        if (NvSettingsExpander.Content is not FrameworkElement panel) return;
        NvSettingsExpander.Content = null;
        NvSaveSettingsButton.Visibility = Visibility.Collapsed;   // the pop-up has its own Save
        LoadNvidiaSettings();
        var locked = !File.Exists(NvSettingsPath());

        ShowOverlay(title, subtitle, panel, locked ? "Finish (settings later)" : "Save",
            onSave: () =>
            {
                if (!File.Exists(NvSettingsPath()))
                {
                    NvidiaLog("The settings file does not exist yet: run the game once, then change the settings here or on the Nvidia - VIctory page.");
                    return true;
                }
                NvSaveSettings_Click(this, new RoutedEventArgs());
                return NvSettingsStatus.Text.StartsWith("Saved", StringComparison.Ordinal);
            },
            onClosed: () =>
            {
                NvSaveSettingsButton.Visibility = Visibility.Visible;
                NvSettingsExpander.Content = panel;
            },
            onSaved: saved);
    }

    /// <summary>Other runners: Settings > Recommended Settings &amp; Launch Options, for this runner.</summary>
    private void OpenRunnerOverlay(RunnerProfile profile, string title, string subtitle, Action? saved)
    {
        if (RunnerSettingsExpander.Content is not FrameworkElement panel) return;
        SelectRunner(profile);   // the recommended settings follow the runner selected on the Launch page
        UpdateGpuState();
        RunnerSettingsExpander.Content = null;
        _launchOptionsTarget = profile;
        LoadLaunchOptionsEditor();
        LaunchOptionsRunnerBox.IsEnabled = false;   // this pop-up is for one runner

        ShowOverlay(title, subtitle, panel, "Save",
            onSave: () =>
            {
                FlushLaunchOptionsSave(force: true);
                return true;
            },
            onClosed: () =>
            {
                FlushLaunchOptionsSave();
                LaunchOptionsRunnerBox.IsEnabled = true;
                RunnerSettingsExpander.Content = panel;
            },
            onSaved: saved);
    }

    /// <summary>Custom runners: Settings > Custom Runners (the GitHub URL boxes).</summary>
    private void OpenCustomOverlay(RunnerProfile profile, string title, string subtitle, Action? saved)
    {
        if (CustomRunnersExpander.Content is not FrameworkElement panel) return;
        CustomRunnersExpander.Content = null;

        ShowOverlay(title, subtitle + " - enter the GitHub URL without .git", panel, "Save",
            onSave: () =>
            {
                CustomRunnerUrlSave_Click(new FrameworkElement { Tag = profile.Id }, new RoutedEventArgs());
                if (!string.IsNullOrWhiteSpace(CustomUrl(profile.Id))) return true;
                MessageBox.Show(this, "Enter the GitHub URL of this runner first.", "Custom Runner",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            },
            onClosed: () => CustomRunnersExpander.Content = panel,
            onSaved: saved);
    }

    // ---- 1-Click-Play: Check Update / Update, Build, Play ----------------------------------------------------------

    private async void OneClickUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (OneClickProfile is not { } profile) return;
        OneClickUpdateButton.IsEnabled = false;
        _oneClickLive = true;
        try
        {
            if (IsNvidiaProfile(profile)) await OneClickNvidiaAsync();
            else
            {
                SelectRunner(profile);
                if (_oneClickUpdateReady) await OneClickUpdateRunnerAsync(profile);
                else await OneClickCheckRunnerAsync(profile);
            }
        }
        catch (Exception ex)
        {
            _oneClickLive = false;
            Log("ERROR: " + ex.Message);
            SetOneClickStatus("Error: " + ex.Message, Brushes.IndianRed);
        }
        finally
        {
            _oneClickLive = false;
            UpdateOneClickState();
        }
    }

    private async Task OneClickCheckRunnerAsync(RunnerProfile profile)
    {
        SetOneClickStatus("Checking for updates...", Brushes.LightSlateGray);
        if (!await CanCheckRunnerUpdatesAsync())
        {
            SetOneClickStatus("Git is not available. Install Git or add it to PATH, then try again.", Brushes.Orange);
            return;
        }

        if (!RunnerService.HasSource(profile))
        {
            _oneClickUpdateReady = true;
            SetOneClickStatus($"{profile.Name} is not downloaded yet. Click Update to download it.", Brushes.Orange);
            return;
        }

        var status = await _runners.CheckForUpdateAsync(profile, sourceOnly: true);
        switch (status)
        {
            case UpdateStatus.UpdateAvailable:
                _oneClickUpdateReady = true;
                SetOneClickStatus("A new release is available. Click Update.", Brushes.Orange);
                break;
            case UpdateStatus.UpToDate:
                _oneClickUpdateReady = false;
                SetOneClickStatus(_runners.IsInstalled(profile)
                    ? "Up to date. Press Play."
                    : "Up to date, but not built yet. Click Build.", Brushes.LimeGreen);
                break;
            default:
                SetOneClickStatus("Could not check for updates (offline?).", Brushes.LightSlateGray);
                break;
        }
    }

    private async Task OneClickUpdateRunnerAsync(RunnerProfile profile)
    {
        SetBusy(true);
        try
        {
            var ok = await _runners.UpdateSourceAsync(profile, OneClickLog, reviewStep: false);
            _oneClickLive = false;
            if (ok)
            {
                _oneClickUpdateReady = false;
                SetOneClickStatus("Source downloaded. Click Build.", Brushes.LimeGreen);
            }
            else
            {
                SetOneClickStatus("The update did not finish. See the log on the Launch page.", Brushes.IndianRed);
            }
            await RefreshVersionAsync();
            await CheckAllRunnersHealthAsync();
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OneClickBuild_Click(object sender, RoutedEventArgs e)
    {
        if (OneClickProfile is not { } profile || IsNvidiaProfile(profile)) return;
        if (!RunnerService.HasSource(profile))
        {
            SetOneClickStatus("Download it first: click Check Update, then Update.", Brushes.Orange);
            return;
        }

        SelectRunner(profile);
        _oneClickLive = true;
        SetBusy(true);
        try
        {
            var ok = await _runners.BuildAsync(profile, _config, OneClickLog);
            _oneClickLive = false;
            _config.SelectedRunnerId = profile.Id;
            _configService.Save(_config);
            SetOneClickStatus(ok ? "Built. Press Play." : "The build did not finish. See the log on the Launch page.",
                ok ? Brushes.LimeGreen : Brushes.IndianRed);
            await RefreshVersionAsync();
            await CheckAllRunnersHealthAsync();
        }
        catch (Exception ex)
        {
            _oneClickLive = false;
            Log("ERROR: " + ex.Message);
            SetOneClickStatus("Error: " + ex.Message, Brushes.IndianRed);
        }
        finally
        {
            _oneClickLive = false;
            SetBusy(false);
        }
    }

    private void OneClickPlay_Click(object sender, RoutedEventArgs e)
    {
        if (OneClickProfile is not { } profile) return;

        if (IsNvidiaProfile(profile))
        {
            if (_nvidiaRunning)
            {
                NvidiaStop_Click(this, new RoutedEventArgs());
                return;
            }
            NvidiaNavButton.IsChecked = true;   // its log is on the Nvidia page
            NvidiaFramegen_Click(this, new RoutedEventArgs());
            return;
        }

        if (_launchCts == null)
        {
            SelectRunner(profile);
            LaunchNavButton.IsChecked = true;   // the game's log and the Stop Game button are on the Launch page
        }
        Launch_Click(this, new RoutedEventArgs());   // while the game runs, this stops it
    }

    /// <summary>Nvidia - VIctory Based has no build: Check Update compares releases, Update downloads victory.exe.</summary>
    private async Task OneClickNvidiaAsync()
    {
        if (_oneClickUpdateReady)
        {
            await NvidiaInstallAsync();
            _oneClickLive = false;
            _oneClickUpdateReady = false;
            SetOneClickStatus(NvidiaInstalled ? "Installed. Press Play." : "The download did not finish. See the log on the Nvidia page.",
                NvidiaInstalled ? Brushes.LimeGreen : Brushes.IndianRed);
            return;
        }

        SetOneClickStatus("Checking for updates...", Brushes.LightSlateGray);
        string latest;
        try { latest = await GetLatestNvidiaTagAsync(); }
        catch
        {
            SetOneClickStatus("Could not check for updates (offline?).", Brushes.LightSlateGray);
            return;
        }

        if (latest.Length == 0)
        {
            SetOneClickStatus("Could not read the latest release.", Brushes.LightSlateGray);
        }
        else if (!NvidiaInstalled)
        {
            _oneClickUpdateReady = true;
            SetOneClickStatus($"Not installed yet. Latest release: {latest}. Click Update to download it.", Brushes.Orange);
        }
        else if (!string.Equals(latest, _config.NvidiaTag, StringComparison.OrdinalIgnoreCase))
        {
            _oneClickUpdateReady = true;
            SetOneClickStatus(string.IsNullOrEmpty(_config.NvidiaTag)
                ? $"Latest release: {latest}. The installed version is unknown. Click Update."
                : $"A new release is available ({_config.NvidiaTag} -> {latest}). Click Update.", Brushes.Orange);
        }
        else
        {
            SetOneClickStatus($"Up to date (release {latest}). Press Play.", Brushes.LimeGreen);
        }
    }
}
