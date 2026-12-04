// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Controls;
using AmericasLauncher.Models;
using Microsoft.Win32;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>
/// ReVIctory (github.com/ReTerryDavis/ReVIctory), a sub-page of Launch next to Darner and FoxHound. Get ReVIctory
/// downloads victory.exe from a release into a folder the user picks (the folder with the game files). Play starts
/// victory.exe there, Stop ends it.
/// </summary>
public partial class MainWindow
{
    private const string ReVIctoryRepo = "ReTerryDavis/ReVIctory";
    private const string ReVIctoryExeName = "victory.exe";

    private bool _reviBusy;
    private bool _reviRunning;
    private CancellationTokenSource? _reviCts;
    private string? _reviNote;
    private Action<string>? _reviSend;
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _reviLogQueue = new();

    private void ReVIctoryLog(string msg) => _reviLogQueue.Enqueue(msg);

    private string ReVIctoryExe => string.IsNullOrWhiteSpace(_config.ReVIctoryFolder) ? "" : Path.Combine(_config.ReVIctoryFolder, ReVIctoryExeName);

    private bool ReVIctoryInstalled => ReVIctoryExe != "" && File.Exists(ReVIctoryExe);

    private void UpdateReVIctoryState()
    {
        if (ReVIctoryStatusText == null) return;
        var installed = ReVIctoryInstalled;
        if (_reviNote != null) ReVIctoryStatusText.Text = _reviNote;
        else if (_reviBusy) ReVIctoryStatusText.Text = "Working...";
        else if (_reviRunning) ReVIctoryStatusText.Text = "Running...";
        else ReVIctoryStatusText.Text = installed
            ? $"Installed: {ReVIctoryExe}" + (string.IsNullOrEmpty(_config.ReVIctoryTag) ? "" : $" (release {_config.ReVIctoryTag})")
            : "Not installed yet. Click Install.";
        ReVIctoryInstallButton.IsEnabled = !_reviBusy && !_reviRunning;
        ReVIctoryCheckButton.IsEnabled = !_reviBusy && installed;
        ReVIctoryPlayButton.IsEnabled = !_reviBusy && !_reviRunning && installed;
        ReVIctoryStopButton.IsEnabled = _reviRunning;
    }

    private static async Task<System.Text.Json.JsonElement> GetReVIctoryApiAsync(string path)
    {
        using var resp = await NvidiaHttp.GetAsync($"https://api.github.com/repos/{ReVIctoryRepo}/{path}");
        resp.EnsureSuccessStatusCode();
        using var doc = System.Text.Json.JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    /// <summary>The victory.exe asset of a release ("" when the release has none).</summary>
    private static string ReVIctoryAssetUrl(System.Text.Json.JsonElement release)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != System.Text.Json.JsonValueKind.Array) return "";
        foreach (var asset in assets.EnumerateArray())
            if (string.Equals(JsonText(asset, "name"), ReVIctoryExeName, StringComparison.OrdinalIgnoreCase))
                return JsonText(asset, "browser_download_url");
        return "";
    }

    private static async Task<(string Tag, string Url)> GetLatestReVIctoryAsync()
    {
        var release = await GetReVIctoryApiAsync("releases/latest");
        var tag = JsonText(release, "tag_name");
        var url = ReVIctoryAssetUrl(release);
        if (tag.Length == 0 || url.Length == 0) throw new InvalidOperationException($"the latest release has no {ReVIctoryExeName}.");
        return (tag, url);
    }

    private static async Task<List<(string Tag, string Url, bool Prerelease)>> ReVIctoryReleasesAsync()
    {
        var releases = await GetReVIctoryApiAsync("releases?per_page=30");
        var list = new List<(string Tag, string Url, bool Prerelease)>();
        if (releases.ValueKind != System.Text.Json.JsonValueKind.Array) return list;
        foreach (var release in releases.EnumerateArray())
        {
            var tag = JsonText(release, "tag_name");
            var url = ReVIctoryAssetUrl(release);
            if (tag.Length == 0 || url.Length == 0) continue;
            var pre = release.TryGetProperty("prerelease", out var p) && p.ValueKind == System.Text.Json.JsonValueKind.True;
            list.Add((tag, url, pre));
        }
        return list;
    }

    private void ReVIctoryInstall_Click(object sender, RoutedEventArgs e) => ReVIctoryInstallMenu.IsOpen = true;

    private async void ReVIctoryInstallLast_Click(object sender, RoutedEventArgs e)
    {
        ReVIctoryInstallMenu.IsOpen = false;
        await ReVIctoryInstallAsync(null, null);
    }

    /// <summary>Install old: lists the releases with a victory.exe and installs the one picked.</summary>
    private async void ReVIctoryInstallOld_Click(object sender, RoutedEventArgs e)
    {
        ReVIctoryInstallMenu.IsOpen = false;
        if (_reviBusy || _reviRunning) return;
        _reviBusy = true;
        _reviNote = "Loading releases...";
        UpdateReVIctoryState();
        List<(string Tag, string Url, bool Prerelease)> releases;
        try { releases = await ReVIctoryReleasesAsync(); }
        catch (Exception ex)
        {
            _reviNote = "Could not load the ReVIctory releases: " + ex.Message;
            return;
        }
        finally
        {
            _reviBusy = false;
            UpdateReVIctoryState();
        }
        _reviNote = null;
        UpdateReVIctoryState();

        if (releases.Count == 0)
        {
            LocBox.Show("No releases with a victory.exe were found.", "ReVIctory", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var win = NewDialog("Install an older version", 520, 560);
        var list = new StackPanel();
        foreach (var (tag, url, pre) in releases)
        {
            var installed = string.Equals(tag, _config.ReVIctoryTag, StringComparison.OrdinalIgnoreCase);
            var label = tag + (pre ? "  (experimental)" : "") + (installed ? "  (installed)" : "");
            var button = new Button
            {
                Content = label,
                Style = (Style)FindResource("SecondaryButton"),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 0, 0, 6),
                ToolTip = tag
            };
            button.Click += async (_, _) =>
            {
                win.Close();
                await ReVIctoryInstallAsync(tag, url);
            };
            list.Children.Add(button);
        }
        var scroll = new ScrollViewer { Content = list, Height = 410, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var close = new Button { Content = "Close", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 8, 18, 8), IsCancel = true };
        win.Content = DialogLayout(new UIElement[] { Txt("Choose a ReVIctory release to download:", 14, "#F8FAFC"), scroll }, close);
        win.ShowDialog();
    }

    /// <summary>Asks for the game exe, then downloads victory.exe into its folder (the same folder as the game files).</summary>
    private async Task ReVIctoryInstallAsync(string? releaseTag, string? downloadUrl)
    {
        if (_reviBusy || _reviRunning) return;
        LocBox.Show(
            "victory.exe must be downloaded into the folder where your game files and the game's exe are " +
            "(the folder that contains game_scarlett_master.exe).\n\nNext, choose the game's exe.",
            "ReVIctory", MessageBoxButton.OK, MessageBoxImage.Information);

        var pick = new OpenFileDialog
        {
            Title = "Choose the game exe (game_scarlett_master.exe)",
            Filter = "Game exe|game_scarlett_master.exe|Executable (*.exe)|*.exe",
            InitialDirectory = !string.IsNullOrWhiteSpace(_config.ReVIctoryGameExe) && File.Exists(_config.ReVIctoryGameExe)
                ? Path.GetDirectoryName(_config.ReVIctoryGameExe)
                : Directory.Exists(_config.GameFolder) ? _config.GameFolder : ""
        };
        if (pick.ShowDialog(this) != true || string.IsNullOrWhiteSpace(pick.FileName)) return;

        var gameExe = Path.GetFullPath(pick.FileName);
        var target = Path.Combine(Path.GetDirectoryName(gameExe)!, ReVIctoryExeName);
        var part = target + ".part";
        _reviBusy = true;
        _reviNote = "Downloading victory.exe...";
        UpdateReVIctoryState();
        try
        {
            string tag, url;
            if (releaseTag == null || downloadUrl == null) (tag, url) = await GetLatestReVIctoryAsync();
            else (tag, url) = (releaseTag, downloadUrl);

            using (var resp = await NvidiaHttp.GetAsync(url, System.Net.Http.HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                await using var input = await resp.Content.ReadAsStreamAsync();
                await using var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None);
                await input.CopyToAsync(output);
            }
            if (File.Exists(target)) File.Delete(target);
            File.Move(part, target);

            _config.ReVIctoryFolder = Path.GetDirectoryName(target)!;
            _config.ReVIctoryGameExe = gameExe;
            _config.ReVIctoryTag = tag;
            _configService.Save(_config);
            _reviNote = null;
        }
        catch (Exception ex)
        {
            _reviNote = "Install failed: " + ex.Message;
        }
        finally
        {
            try { if (File.Exists(part)) File.Delete(part); } catch (IOException) { }
            _reviBusy = false;
            UpdateReVIctoryState();
        }
    }

    private async void ReVIctoryCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_reviBusy || _reviRunning) return;
        _reviBusy = true;
        _reviNote = "Checking for updates...";
        UpdateReVIctoryState();
        try
        {
            var (tag, _) = await GetLatestReVIctoryAsync();
            _reviNote = string.IsNullOrEmpty(_config.ReVIctoryTag) ? $"Latest release: {tag}. Click Install to download it."
                : string.Equals(tag, _config.ReVIctoryTag, StringComparison.OrdinalIgnoreCase) ? $"Up to date (release {tag})."
                : $"A new release is available ({_config.ReVIctoryTag} -> {tag}). Click Install to update.";
        }
        catch (Exception ex)
        {
            _reviNote = "Could not check for updates: " + ex.Message;
        }
        finally
        {
            _reviBusy = false;
            UpdateReVIctoryState();
        }
    }

    private void ReVIctoryReleases_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo($"https://github.com/{ReVIctoryRepo}/releases") { UseShellExecute = true });

    /// <summary>Play: starts victory.exe in the game folder it was downloaded to.</summary>
    private async void ReVIctoryPlay_Click(object sender, RoutedEventArgs e)
    {
        if (!ReVIctoryInstalled || _reviRunning || _reviBusy) return;
        var exe = ReVIctoryExe;
        var cts = new CancellationTokenSource();
        _reviCts = cts;
        _reviRunning = true;
        _reviNote = null;
        UpdateReVIctoryState();
        try
        {
            var args = string.IsNullOrWhiteSpace(_config.ReVIctoryGameExe) ? "" : $"run \"{_config.ReVIctoryGameExe}\" --execute";
            ReVIctoryLog($"> {exe} {args}".TrimEnd());
            var code = await ProcessRunner.RunInteractiveAsync(
                exe, args, Path.GetDirectoryName(exe), ReVIctoryLog,
                send => { _reviSend = send; },
                cts.Token);
            _reviNote = $"victory.exe exited with code {code}.";
            ReVIctoryLog(_reviNote);
        }
        catch (OperationCanceledException)
        {
            _reviNote = "Stopped.";
            ReVIctoryLog(_reviNote);
        }
        catch (Exception ex)
        {
            _reviNote = "ERROR: " + ex.Message;
            ReVIctoryLog(_reviNote);
        }
        finally
        {
            _reviSend = null;
            _reviCts = null;
            cts.Dispose();
            _reviRunning = false;
            UpdateReVIctoryState();
        }
    }

    private void ReVIctoryStop_Click(object sender, RoutedEventArgs e) => _reviCts?.Cancel();

    private void ReVIctoryInputBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        e.Handled = true;
        SendReVIctoryInput();
    }

    private void ReVIctorySend_Click(object sender, RoutedEventArgs e) => SendReVIctoryInput();

    /// <summary>The input line works at any time; it reaches victory.exe only while it is running.</summary>
    private void SendReVIctoryInput()
    {
        var text = ReVIctoryInputBox.Text;
        ReVIctoryInputBox.Clear();
        ReVIctoryLog($"> {text}");
        if (_reviSend != null) _reviSend(text);
        else ReVIctoryLog("(victory.exe is not running, so nothing received this.)");
    }
}
