// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>
/// CNF's "1.5. Get Community Fix" (gamingwithhomie/larp releases). Install V lists the releases, newest first, and installs one:
/// - an exe is put in place of bin\larp.exe;
/// - a zip under 30 MB is an update: all of its contents are extracted into the CNF-Larp folder (not bin).
/// Zips of 30 MB or more are full builds and are never installed. For several platforms only the Windows file is used.
/// The first fix keeps the normal bin\larp.exe as bin\larp-original.exe; Delete Community fix puts it back.
/// </summary>
public partial class MainWindow
{
    private const string CnfFixApi = "https://api.github.com/repos/gamingwithhomie/larp";
    private const string CnfFixPage = "https://github.com/gamingwithhomie/larp";
    private const long CnfFixFullSizeLimit = 30L * 1024 * 1024;

    private bool _cnfFixBusy;
    private string? _cnfFixNote;
    private string? _cnfFixLatestTag;

    /// <summary>One installable release. Kind: "exe" (replaces larp.exe) or "update" (zip, extracted into the CNF folder).</summary>
    private sealed record CnfFixRelease(string Tag, DateTimeOffset Published, string Url, string Kind, string FileName);

    private static string CnfBinPath => Path.Combine(CnfFolderPath, "bin");

    /// <summary>The normal larp.exe, kept while the community fix is applied. Restored by Delete Community fix.</summary>
    private static string CnfOriginalPath => Path.Combine(CnfBinPath, "larp-original.exe");

    /// <summary>The normal runner is installed when its larp.exe is in bin.</summary>
    private static bool CnfNormalRunnerInstalled => File.Exists(Path.Combine(CnfBinPath, "larp.exe"));

    private void UpdateCnfFixState()
    {
        if (CnfFixStatusText == null) return;
        var normal = CnfNormalRunnerInstalled;
        var applied = normal && !string.IsNullOrEmpty(_config.CnfFixTag);
        var idle = !_cnfFixBusy && !_cnfRunning && !_cnfBusy;

        CnfFixWarningText.Visibility = normal ? Visibility.Collapsed : Visibility.Visible;
        if (_cnfConfiguring)
        {
            // configure.cmd is running in the log: say where to continue instead of the patch state.
            CnfFixAppliedText.Text = Localizer.T("Please continue from the log below.");
            CnfFixAppliedText.Foreground = (Brush)new BrushConverter().ConvertFromString("#FACC15")!;
        }
        else
        {
            CnfFixAppliedText.Text = applied ? "(Patch applied)" : "(Not applied, but not required)";
            CnfFixAppliedText.Foreground = (Brush)new BrushConverter().ConvertFromString(applied ? "#4ADE80" : "#FACC15")!;
        }
        CnfFixDeleteButton.IsEnabled = applied && idle && File.Exists(CnfOriginalPath);
        CnfFixInstallOldButton.IsEnabled = normal && idle;
        CnfFixCheckButton.IsEnabled = idle;

        if (_cnfFixNote != null) CnfFixStatusText.Text = _cnfFixNote;
        else if (_cnfFixBusy) CnfFixStatusText.Text = "Working...";
        else if (!normal) CnfFixStatusText.Text = "";
        else if (!applied) CnfFixStatusText.Text = "Not applied yet. Click Install V.";
        else if (_cnfFixLatestTag != null && !string.Equals(_cnfFixLatestTag, _config.CnfFixTag, StringComparison.OrdinalIgnoreCase))
            CnfFixStatusText.Text = $"Applied: {_config.CnfFixTag}. Update available: {_cnfFixLatestTag}.";
        else CnfFixStatusText.Text = $"Applied: {_config.CnfFixTag}.";
    }

    private static async Task<JsonElement> GetCnfFixApiAsync(string path)
    {
        using var resp = await NvidiaHttp.GetAsync($"{CnfFixApi}/{path}");
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    /// <summary>
    /// The file of a release to install, or null when there is none for Windows. An exe comes first, then a zip update.
    /// A zip of 30 MB or more is a full build and is never picked.
    /// </summary>
    private static CnfFixRelease? PickCnfFix(JsonElement release)
    {
        var tag = JsonText(release, "tag_name");
        if (tag.Length == 0) return null;
        if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) return null;

        var published = DateTimeOffset.MinValue;
        if (release.TryGetProperty("published_at", out var pub) && pub.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(pub.GetString(), out var parsed)) published = parsed;

        var exes = new List<(string Name, string Url)>();
        var zips = new List<(string Name, string Url)>();
        if (release.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            foreach (var asset in assets.EnumerateArray())
            {
                var name = JsonText(asset, "name");
                var url = JsonText(asset, "browser_download_url");
                if (name.Length == 0 || url.Length == 0) continue;
                var size = asset.TryGetProperty("size", out var sz) && sz.ValueKind == JsonValueKind.Number ? sz.GetInt64() : 0;
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exes.Add((name, url));
                else if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && size < CnfFixFullSizeLimit) zips.Add((name, url));
            }

        if (PickWindowsFile(exes) is { } exe) return new CnfFixRelease(tag, published, exe.Url, "exe", exe.Name);
        if (PickWindowsFile(zips) is { } zip) return new CnfFixRelease(tag, published, zip.Url, "update", zip.Name);
        return null;
    }

    /// <summary>
    /// The Windows file: the one named for Windows; else the only file, unless it is named for another platform.
    /// </summary>
    private static (string Name, string Url)? PickWindowsFile(List<(string Name, string Url)> files)
    {
        var windows = files.Where(f => f.Name.Contains("windows", StringComparison.OrdinalIgnoreCase)).ToList();
        if (windows.Count > 0) return windows[0];
        var other = files.Where(f => f.Name.Contains("linux", StringComparison.OrdinalIgnoreCase)
                                  || f.Name.Contains("mac", StringComparison.OrdinalIgnoreCase)
                                  || f.Name.Contains("osx", StringComparison.OrdinalIgnoreCase)).ToList();
        var unnamed = files.Where(f => !other.Contains(f)).ToList();
        return unnamed.Count == 1 ? unnamed[0] : null;
    }

    /// <summary>All installable releases, newest first by publish time.</summary>
    private static async Task<List<CnfFixRelease>> FetchCnfFixReleasesAsync()
    {
        var list = new List<CnfFixRelease>();
        var releases = await GetCnfFixApiAsync("releases?per_page=30");
        if (releases.ValueKind == JsonValueKind.Array)
            foreach (var release in releases.EnumerateArray())
                if (PickCnfFix(release) is { } fix) list.Add(fix);
        return list.OrderByDescending(r => r.Published).ToList();
    }

    private async void CnfFixCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_cnfFixBusy) return;
        _cnfFixBusy = true;
        _cnfFixNote = "Checking for updates...";
        UpdateCnfFixState();
        try
        {
            var list = await FetchCnfFixReleasesAsync();
            _cnfFixLatestTag = list.FirstOrDefault()?.Tag;
            _cnfFixNote = _cnfFixLatestTag == null ? "No Windows fix was found in the releases."
                : string.Equals(_cnfFixLatestTag, _config.CnfFixTag, StringComparison.OrdinalIgnoreCase) && _config.CnfFixTag.Length > 0
                    ? $"Up to date ({_cnfFixLatestTag})."
                    : $"Latest fix: {_cnfFixLatestTag}. Click Install V to choose and apply it.";
        }
        catch (Exception ex)
        {
            _cnfFixNote = "Could not read the fix releases: " + ex.Message;
        }
        finally
        {
            _cnfFixBusy = false;
            UpdateCnfFixState();
        }
    }

    private void CnfFixGitHub_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(CnfFixPage) { UseShellExecute = true });

    /// <summary>Install V: the releases, newest first, to pick one from.</summary>
    private async void CnfFixInstallOld_Click(object sender, RoutedEventArgs e)
    {
        if (_cnfFixBusy || _cnfRunning || _cnfBusy) return;
        _cnfFixBusy = true;
        _cnfFixNote = "Loading releases...";
        UpdateCnfFixState();
        List<CnfFixRelease> list = new();
        try
        {
            list = await FetchCnfFixReleasesAsync();
            _cnfFixNote = list.Count == 0 ? "No Windows fix was found in the releases." : null;
        }
        catch (Exception ex)
        {
            _cnfFixNote = "Could not load the fix releases: " + ex.Message;
        }
        finally
        {
            _cnfFixBusy = false;
            UpdateCnfFixState();
        }
        if (list.Count == 0) return;

        var win = NewDialog("Install V", 540, 560);
        var stack = new StackPanel();
        foreach (var fix in list)
        {
            var applied = string.Equals(fix.Tag, _config.CnfFixTag, StringComparison.OrdinalIgnoreCase) && _config.CnfFixTag.Length > 0;
            var button = new Button
            {
                Content = $"{fix.Tag}   {fix.Published:yyyy-MM-dd}   ({(fix.Kind == "exe" ? "exe" : "update zip")})" + (applied ? "   (applied)" : ""),
                Style = (Style)FindResource("SecondaryButton"),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 0, 0, 6)
            };
            button.Click += async (_, _) =>
            {
                win.Close();
                await CnfFixInstallAsync(fix);
            };
            stack.Children.Add(button);
        }
        var close = new Button { Content = "Close", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 8, 18, 8), IsCancel = true };
        win.Content = DialogLayout(new UIElement[] { Txt("Choose a fix release (newest first):", 14, "#F8FAFC"), new ScrollViewer { Content = stack, Height = 410, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } }, close);
        win.ShowDialog();
    }

    private void CnfFixDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_cnfFixBusy || _cnfRunning || _cnfBusy) return;
        if (string.IsNullOrEmpty(_config.CnfFixTag) || !File.Exists(CnfOriginalPath)) return;
        try
        {
            File.Move(CnfOriginalPath, Path.Combine(CnfBinPath, "larp.exe"), overwrite: true);
            _config.CnfFixTag = "";
            _configService.Save(_config);
            _cnfFixNote = null;
            CnfLog("Community fix deleted: the normal larp.exe is back.");
        }
        catch (Exception ex)
        {
            _cnfFixNote = "Delete failed (is the game still running?): " + ex.Message;
        }
        finally
        {
            UpdateCnfFixState();
        }
    }

    /// <summary>Installs one release: an exe replaces bin\larp.exe; a zip update is extracted into the CNF folder.</summary>
    private async Task CnfFixInstallAsync(CnfFixRelease fix)
    {
        if (_cnfFixBusy || _cnfRunning || _cnfBusy) return;
        if (!CnfNormalRunnerInstalled)
        {
            LocBox.Show("Download the normal runner first: 1. Get the runner.", "CNF", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var temp = Path.Combine(Path.GetTempPath(), "AmericasLauncher-fix-" + Guid.NewGuid().ToString("N") + Path.GetExtension(fix.FileName));
        var target = Path.Combine(CnfBinPath, "larp.exe");
        _cnfFixBusy = true;
        _cnfFixNote = $"Downloading {fix.FileName}...";
        UpdateCnfFixState();
        try
        {
            using (var resp = await NvidiaHttp.GetAsync(fix.Url, System.Net.Http.HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                await using var fs = File.Create(temp);
                await resp.Content.CopyToAsync(fs);
            }

            // The first fix keeps the normal larp.exe; a later fix only replaces what it brings.
            var firstFix = string.IsNullOrEmpty(_config.CnfFixTag);
            if (fix.Kind == "exe")
            {
                var head = new byte[2];
                using (var fs = File.OpenRead(temp))
                    if (await fs.ReadAsync(head.AsMemory(0, 2)) < 2 || head[0] != (byte)'M' || head[1] != (byte)'Z')
                        throw new InvalidDataException("the download is not a Windows program.");
                if (firstFix) File.Copy(target, CnfOriginalPath, overwrite: true);
                File.Copy(temp, target, overwrite: true);
            }
            else
            {
                if (firstFix) File.Copy(target, CnfOriginalPath, overwrite: true);
                var count = CnfExtractUpdate(temp, CnfFolderPath);
                CnfLog($"Update zip {fix.FileName}: {count} files put into {CnfFolderPath}.");
            }

            _config.CnfFixTag = fix.Tag;
            _configService.Save(_config);
            _cnfFixNote = null;
            CnfLog($"Community fix {fix.Tag} applied ({fix.FileName}).");
            // The patch is in place: run configure.cmd in the log again, as after a fresh install.
            await CnfConfigureAsync();
            await CnfConfigureAsync();   // the patch changes the runner, so configure runs again in the log
        }
        catch (Exception ex)
        {
            _cnfFixNote = "Install failed (is the game still running?): " + ex.Message;
        }
        finally
        {
            _cnfFixBusy = false;
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
            UpdateCnfFixState();
        }
    }

    private static string CnfEntryName(ZipArchiveEntry entry) => entry.FullName.Replace('\\', '/').TrimStart('/');

    /// <summary>
    /// The folder that holds bin\larp.exe inside an update zip, as a prefix such as "Larp/" (or "" when bin is at the root).
    /// The zip may keep bin in a folder and have other files beside it; only the folder that holds bin is used.
    /// </summary>
    private static string CnfZipBase(ZipArchive zip)
    {
        string? best = null;
        var bestDepth = int.MaxValue;
        var ambiguous = false;
        foreach (var entry in zip.Entries)
        {
            var name = CnfEntryName(entry);
            if (!name.EndsWith("bin/larp.exe", StringComparison.OrdinalIgnoreCase)) continue;
            var baseDir = name[..^"bin/larp.exe".Length];
            if (baseDir.Length > 0 && !baseDir.EndsWith('/')) continue;
            var depth = baseDir.Count(c => c == '/');
            if (depth < bestDepth) { best = baseDir; bestDepth = depth; ambiguous = false; }
            else if (depth == bestDepth && !string.Equals(best, baseDir, StringComparison.OrdinalIgnoreCase)) ambiguous = true;
        }
        if (best == null) throw new InvalidDataException("the update zip has no bin\\larp.exe.");
        if (ambiguous) throw new InvalidDataException("the update zip has more than one bin\\larp.exe.");
        return best;
    }

    /// <summary>
    /// Extracts an update zip into the CNF folder. A wrapper folder is removed, so Larp\bin\larp.exe lands in bin\larp.exe.
    /// The zip must contain bin\larp.exe; it is checked before anything is written and compared again after extraction.
    /// </summary>
    private static int CnfExtractUpdate(string zipPath, string folder)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var prefix = CnfZipBase(zip);
        var larp = zip.Entries.First(e => string.Equals(CnfEntryName(e), prefix + "bin/larp.exe", StringComparison.OrdinalIgnoreCase));

        Directory.CreateDirectory(folder);
        var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        var count = 0;
        foreach (var entry in zip.Entries)
        {
            var name = CnfEntryName(entry);
            if (prefix.Length > 0)
            {
                if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                name = name[prefix.Length..];
            }
            if (name.Length == 0) continue;
            var target = Path.GetFullPath(Path.Combine(folder, name.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("unsafe path in the zip: " + entry.FullName);
            if (name.EndsWith('/'))
            {
                Directory.CreateDirectory(target);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
            count++;
        }

        var placed = Path.Combine(folder, "bin", "larp.exe");
        using (var es = larp.Open())
        using (var ms = new MemoryStream())
        {
            es.CopyTo(ms);
            if (!ms.ToArray().AsSpan().SequenceEqual(File.ReadAllBytes(placed)))
                throw new IOException("bin\\larp.exe was not replaced.");
        }
        return count;
    }
}
