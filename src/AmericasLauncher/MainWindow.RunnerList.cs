// SPDX-License-Identifier: GPL-2.0-only
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

// The Launch page runner list: Custom Runners that were added, favourites, and the "Add Custom Runner" card.
public partial class MainWindow
{
    /// <summary>True while RebuildLaunchList swaps the list: selection changes then have no side effects.</summary>
    private bool _rebuildingLaunchList;

    /// <summary>Custom runner id -> the name from Data\runners.json, restored when a Custom Runner is removed.</summary>
    private readonly Dictionary<string, string> _defaultCustomNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The last entry of the list. It is not a runner and is never selected.</summary>
    private readonly RunnerProfile _addCustomItem = new() { Id = RunnerProfile.AddCustomItemId, Name = "Add Custom Runner" };

    private static bool SameId(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Existing users keep their Custom Runners: a slot with a URL or a name counts as added.</summary>
    private void MigrateAddedCustomRunners()
    {
        var before = string.Join(",", _config.AddedCustomRunners);
        var added = _config.AddedCustomRunners.Where(IsCustomId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (added.Count == 0)
        {
            foreach (var id in CustomIds)
            {
                var named = _config.CustomRunnerNames.TryGetValue(id, out var n) && !string.IsNullOrWhiteSpace(n);
                if (!string.IsNullOrWhiteSpace(CustomUrl(id)) || named) added.Add(id);
            }
        }
        _config.AddedCustomRunners = added;
        if (before != string.Join(",", added)) _configService.Save(_config);
    }

    /// <summary>The runners of the Launch list before favourites are applied: the built-in ones, the page runners, then the added Custom Runners.</summary>
    private IEnumerable<RunnerProfile> LaunchRunnerCandidates()
    {
        foreach (var p in _profiles.Where(p => !p.IsCustom && !p.IsPageRunner))
            yield return p;
        foreach (var p in PageRunners())
            yield return p;
        foreach (var id in _config.AddedCustomRunners)
            if (_profiles.FirstOrDefault(p => SameId(p.Id, id)) is { } custom)
                yield return custom;
    }

    /// <summary>
    /// Builds what the Launch list shows: favourites first, then the other runners (each group in its original order), then
    /// the "Add Custom Runner" card while fewer than 3 are added. The previous selection is restored by id without any
    /// side effects; callers that change the selection run <see cref="OnRunnerSelectionChangedAsync"/> themselves.
    /// </summary>
    private void RebuildLaunchList(string? select = null, bool selectFirst = false)
    {
        var wanted = selectFirst ? null : select ?? Selected?.Id ?? _config.SelectedRunnerId;
        _rebuildingLaunchList = true;
        try
        {
            var runners = LaunchRunnerCandidates().ToList();
            foreach (var r in runners) r.IsFavorite = _config.FavoriteRunnerIds.Contains(r.Id, StringComparer.OrdinalIgnoreCase);
            var ordered = runners.Where(r => r.IsFavorite).Concat(runners.Where(r => !r.IsFavorite)).ToList();

            _launchProfiles.Clear();
            _launchProfiles.AddRange(ordered);
            var items = new List<RunnerProfile>(ordered);
            if (_config.AddedCustomRunners.Count < CustomIds.Length) items.Add(_addCustomItem);

            RunnerBox.ItemsSource = items;
            RunnerBox.SelectedItem = ordered.FirstOrDefault(p => SameId(p.Id, wanted)) ?? ordered.FirstOrDefault();
            UpdateCustomRunnerBlocks();
            SyncPageRunnerStates();
        }
        finally { _rebuildingLaunchList = false; }
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Localizer.Apply(RunnerBox));   // the new cards' tooltips and label
    }

    private async Task OnRunnerSelectionChangedAsync()
    {
        if (_rebuildingLaunchList) return;
        if (RunnerBox.SelectedItem is RunnerProfile { IsAddItem: true })
        {
            // Not a runner: put the selection back (the card's own button adds a Custom Runner).
            _rebuildingLaunchList = true;
            try { RunnerBox.SelectedItem = _launchProfiles.FirstOrDefault(p => SameId(p.Id, _config.SelectedRunnerId)) ?? _launchProfiles.FirstOrDefault(); }
            finally { _rebuildingLaunchList = false; }
            return;
        }
        if (Selected is { } profile)
        {
            _config.SelectedRunnerId = profile.Id;
            _configService.Save(_config);
        }
        UpdateRunnerLegendAndButtons(Selected);
        UpdateLeilaButtons();
        await RefreshVersionAsync();
    }

    // ---- Add / remove Custom Runners ------------------------------------------------------------------------------

    private System.Windows.Controls.StackPanel CustomBlock(string id) => id.ToLowerInvariant() switch
    {
        "custom2" => CustomRunnerBlock2,
        "custom3" => CustomRunnerBlock3,
        _ => CustomRunnerBlock1
    };

    /// <summary>Settings > Custom Runners shows a URL block only for added slots (or only <paramref name="only"/>, in the pop-up).</summary>
    private string? _customPopupSlot;   // set while a custom runner's settings pop-up shows its URL block

    private void UpdateCustomRunnerBlocks(string? only = null)
    {
        only ??= _customPopupSlot;
        var first = true;
        foreach (var id in CustomIds)
        {
            var show = only != null ? SameId(id, only) : _config.AddedCustomRunners.Contains(id, StringComparer.OrdinalIgnoreCase);
            var block = CustomBlock(id);
            block.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) continue;
            block.Margin = new Thickness(0, first ? 0 : 16, 0, 0);
            first = false;
        }
        if (only == null) CustomRunnerCard.Visibility = _config.AddedCustomRunners.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddCustomRunner_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        var free = CustomIds.FirstOrDefault(id => !_config.AddedCustomRunners.Contains(id, StringComparer.OrdinalIgnoreCase));
        if (free == null || _profiles.FirstOrDefault(p => SameId(p.Id, free)) is not { } profile) return;

        var previousId = Selected?.Id ?? _config.SelectedRunnerId;
        _config.AddedCustomRunners.Add(free);
        _configService.Save(_config);
        RebuildLaunchList(free);
        _ = OnRunnerSelectionChangedAsync();   // the rebuild is silent; the new runner is now the selected one
        var kept = ShowRunnerSettingsPopup(profile, finishSetup: false, isNew: true);   // name and GitHub URL
        if (kept || !string.IsNullOrWhiteSpace(profile.GitUrl)) return;

        // Cancelled (or closed) without a URL: undo the add and go back to the runner that was selected before.
        var (box, status) = CustomUi(free);
        if (box != null) box.Text = "";
        if (status != null) status.Text = "";
        _config.AddedCustomRunners.RemoveAll(x => SameId(x, free));
        _configService.Save(_config);
        RebuildLaunchList(previousId);
        _ = OnRunnerSelectionChangedAsync();
    }

    /// <summary>Takes a Custom Runner off the list: clears its URL and name. Nothing on disk is deleted.</summary>
    private void RemoveCustomRunner(RunnerProfile profile)
    {
        var id = profile.Id;
        SetCustomUrl(id, "");
        profile.GitUrl = "";
        var (box, status) = CustomUi(id);
        if (box != null) box.Text = "";
        if (status != null) status.Text = "";

        _config.CustomRunnerNames.Remove(id);
        if (_defaultCustomNames.TryGetValue(id, out var defaultName)) profile.Name = defaultName;
        _config.AddedCustomRunners.RemoveAll(x => SameId(x, id));
        _config.FavoriteRunnerIds.RemoveAll(x => SameId(x, id));
        profile.IsFavorite = false;
        profile.HealthState = RunnerHealthState.NotInstalled;
        if (SameId(_config.OneClickRunnerId, id))
        {
            _config.OneClickRunnerId = "";
            _oneClickUpdateReady = false;
        }
        _configService.Save(_config);

        RebuildLaunchList(selectFirst: true);
        UpdateOneClickState();
        _ = OnRunnerSelectionChangedAsync();
    }

    // ---- Page runners: Darner, FoxHound, ReVIctory -----------------------------------------------------------------
    // Listed here as well as in the sidebar. Their own pages install, start and set them up: the Launch panel only
    // shows their state and calls those pages' handlers. CNF stays on its own page and is not listed.

    private readonly RunnerProfile _foxHoundItem = new() { Id = "foxhound", Name = "FoxHound", Notes = "Settings on its own page" };
    private readonly RunnerProfile _reVIctoryItem = new() { Id = "revictory", Name = "ReVIctory", Notes = "Settings on its own page" };

    /// <summary>Darner (its entry in Data\runners.json), FoxHound and ReVIctory, in the sidebar's order.</summary>
    private IEnumerable<RunnerProfile> PageRunners()
    {
        if (_profiles?.FirstOrDefault(IsNvidiaProfile) is { } darner) yield return darner;
        yield return _foxHoundItem;
        yield return _reVIctoryItem;
    }

    private bool PageRunnerInstalled(RunnerProfile p) =>
        IsNvidiaProfile(p) ? NvidiaInstalled : SameId(p.Id, "foxhound") ? FoxHoundInstalled : ReVIctoryInstalled;

    /// <summary>Downloading, checking or unpacking on its page.</summary>
    private bool PageRunnerBusy(RunnerProfile p) =>
        IsNvidiaProfile(p) ? _nvidiaBusy : SameId(p.Id, "foxhound") ? _foxBusy : _reviBusy;

    /// <summary>Darner and ReVIctory run inside the launcher (their log is on their page); FoxHound runs in its own window.</summary>
    private bool PageRunnerRunning(RunnerProfile p) =>
        IsNvidiaProfile(p) ? _nvidiaRunning : !SameId(p.Id, "foxhound") && _reviRunning;

    private (string Exe, string Tag) PageRunnerFiles(RunnerProfile p) =>
        IsNvidiaProfile(p) ? (NvidiaExe, _config.NvidiaTag)
        : SameId(p.Id, "foxhound") ? (FoxHoundExe, _config.FoxHoundTag)
        : (ReVIctoryExe, _config.ReVIctoryTag);

    private RadioButton PageRunnerNavButton(RunnerProfile p) =>
        IsNvidiaProfile(p) ? NvidiaNavButton : SameId(p.Id, "foxhound") ? FoxHoundNavButton : ReVIctoryNavButton;

    /// <summary>
    /// The page runners' cards follow their own installed check (green = installed, dark = not). Called when the list is
    /// built and whenever one of their pages updates its state (after an install, a delete, a start or a stop).
    /// </summary>
    private void SyncPageRunnerStates()
    {
        if (_config == null || _profiles == null) return;   // a page updated its state before the list exists
        foreach (var p in PageRunners())
            p.HealthState = PageRunnerInstalled(p) ? RunnerHealthState.UpToDate : RunnerHealthState.NotInstalled;
        if (Selected is { IsPageRunner: true }) UpdatePageRunnerUi();
    }

    /// <summary>
    /// Sets the panel's actions for the selected runner. A page runner gets Launch Game (or Install when it is not
    /// installed), Install / Update and Open page; Update Source, Build and GitHub belong to the git runners and are hidden.
    /// Called after every other button update, so it has the last word.
    /// </summary>
    private void UpdatePageRunnerUi()
    {
        if (PageRunnerOpenButton == null) return;
        var review = _config.ReviewBeforeBuild;
        if (Selected is not { IsPageRunner: true } page)
        {
            UpdateSourceButton.Visibility = review ? Visibility.Visible : Visibility.Collapsed;
            InstallButton.Content = review ? "⚙  Build" : "Install / Update";
            InstallButton.ToolTip = review ? "Build the source that is already downloaded. The source is not updated." : null;
            RunnerGithubButton.Visibility = Visibility.Visible;
            PageRunnerOpenButton.Visibility = Visibility.Collapsed;
            PageRunnerEmptyState.Visibility = Visibility.Collapsed;   // the normal runners' log is back
            VersionText.Visibility = Visibility.Visible;
            if (_launchCts == null) LaunchButton.Content = "▶  Launch Game";
            return;
        }

        var installed = PageRunnerInstalled(page);
        var busy = PageRunnerBusy(page);
        var running = PageRunnerRunning(page);
        var (exe, tag) = PageRunnerFiles(page);
        var idle = !busy && !running && _launchCts == null;

        UpdateSourceButton.Visibility = Visibility.Collapsed;
        RunnerGithubButton.Visibility = Visibility.Collapsed;
        PageRunnerOpenButton.Visibility = Visibility.Visible;
        LaunchButton.Content = installed ? "▶  Launch Game" : "Install";
        LaunchButton.IsEnabled = idle;
        InstallButton.Content = "Install / Update";
        InstallButton.ToolTip = null;
        InstallButton.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;   // not installed: the primary button installs
        InstallButton.IsEnabled = idle;

        RunnerColorLegendText.Text = installed ? $"Installed: {exe}" : "Not installed yet. Click Install.";
        // Only a real version is worth a line; "not installed" is already said above and "unknown" says nothing.
        var hasVersion = installed && !string.IsNullOrWhiteSpace(tag);
        VersionText.Text = hasVersion ? "Emulator version: " + tag : "";
        VersionText.Visibility = hasVersion ? Visibility.Visible : Visibility.Collapsed;
        PageRunnerEmptyText.Text = string.Format(Localizer.T("Progress and logs for {0} are on its page."), page.Name);
        PageRunnerEmptyState.Visibility = Visibility.Visible;
        if (running) SetStatus("Running...", ThemeBrushes.Get("Accent.Light"));
        else if (busy) SetStatus("Working...", ThemeBrushes.Get("Accent.Light"));
        else if (installed) SetStatus("Installed", ThemeBrushes.Get("Status.SuccessVivid"));
        else SetStatus("Not installed", ThemeBrushes.Get("Text.StatusIdle"));
    }

    /// <summary>
    /// Primary button of a page runner: Install when it is not installed, else start it. Install, Darner and ReVIctory
    /// switch to their page first: the install menu, the progress, the game's log and Stop are there. FoxHound opens
    /// its own window, so the Launch page stays.
    /// </summary>
    private void PageRunnerPrimary(RunnerProfile p)
    {
        if (!PageRunnerInstalled(p)) { PageRunnerInstall(p); return; }
        if (SameId(p.Id, "foxhound")) { FoxHoundOpen_Click(this, new RoutedEventArgs()); return; }
        OpenPageRunnerPage(p);
        if (IsNvidiaProfile(p)) NvidiaFramegen_Click(this, new RoutedEventArgs());
        else ReVIctoryPlay_Click(this, new RoutedEventArgs());
    }

    /// <summary>Install / Update of a page runner: its page's own Install (the menu with Install last and Install old).</summary>
    private void PageRunnerInstall(RunnerProfile p)
    {
        if (!RequireGamePaths()) return;   // the pages' handlers ask the same; checked here so the page does not open for nothing
        OpenPageRunnerPage(p);
        // The install menu opens under the page's Install button: wait until the page is laid out.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (IsNvidiaProfile(p)) NvidiaInstall_Click(this, new RoutedEventArgs());
            else if (SameId(p.Id, "foxhound")) FoxHoundInstall_Click(this, new RoutedEventArgs());
            else ReVIctoryInstall_Click(this, new RoutedEventArgs());
        });
    }

    private void OpenPageRunnerPage(RunnerProfile p) => PageRunnerNavButton(p).IsChecked = true;

    private void PageRunnerOpen_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is { IsPageRunner: true } p) OpenPageRunnerPage(p);
    }

    // ---- Favourites ----------------------------------------------------------------------------------------------

    private void ToggleFavorite_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;   // not a click on the card
        if (sender is not System.Windows.Controls.Button { Tag: RunnerProfile profile }) return;

        var nowFavorite = !_config.FavoriteRunnerIds.Contains(profile.Id, StringComparer.OrdinalIgnoreCase);
        _config.FavoriteRunnerIds.RemoveAll(x => SameId(x, profile.Id));
        if (nowFavorite) _config.FavoriteRunnerIds.Add(profile.Id);
        _configService.Save(_config);

        RebuildLaunchList();   // keeps the selection
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (RunnerBox.ItemContainerGenerator.ContainerFromItem(profile) is not DependencyObject container) return;
            if (FindByName<System.Windows.Controls.Button>(container, "StarButton") is not { } star) return;
            star.Focus();   // the card was rebuilt: keep keyboard and controller focus on its star
            if (nowFavorite) PopStar(star);
        });
    }

    /// <summary>A short scale pop on the star that was just filled (skipped when Windows animations are off).</summary>
    private static void PopStar(FrameworkElement star)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var scale = new ScaleTransform(1, 1);
        star.RenderTransformOrigin = new Point(0.5, 0.5);
        star.RenderTransform = scale;
        var pop = new DoubleAnimationUsingKeyFrames();
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.3, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90)), new CubicEase { EasingMode = EasingMode.EaseOut }));
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200)), new CubicEase { EasingMode = EasingMode.EaseInOut }));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
    }

    private static T? FindByName<T>(DependencyObject root, string name) where T : FrameworkElement
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T fe && fe.Name == name) return fe;
            if (FindByName<T>(child, name) is { } found) return found;
        }
        return null;
    }
}
