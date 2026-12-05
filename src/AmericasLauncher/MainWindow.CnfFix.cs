// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>
/// CNF's "1.5. Get Community Fix": the community patch (gamingwithhomie/larp releases) for larp.exe. Install downloads its
/// larp.exe and replaces %LOCALAPPDATA%\CNF-Larp\bin\larp.exe. It needs the normal runner first. A normal runner install
/// overwrites larp.exe, so the patch is then cleared and must be applied again.
/// </summary>
public partial class MainWindow
{
    private const string CnfFixApi = "https://api.github.com/repos/gamingwithhomie/larp";
    private const string CnfFixPage = "https://github.com/gamingwithhomie/larp";

    private bool _cnfFixBusy;
    private string? _cnfFixLatestTag;
    private string? _cnfFixLatestUrl;
    private string? _cnfFixNote;

    private static string CnfBinPath => Path.Combine(CnfFolderPath, "bin");

    /// <summary>The normal runner is installed when its larp.exe is in bin.</summary>
    private static bool CnfNormalRunnerInstalled => File.Exists(Path.Combine(CnfBinPath, "larp.exe"));

    private void UpdateCnfFixState()
    {
        if (CnfFixStatusText == null) return;
        var normal = CnfNormalRunnerInstalled;
        var applied = normal && !string.IsNullOrEmpty(_config.CnfFixTag);
        var idle = !_cnfFixBusy && !_cnfRunning && !_cnfBusy;

        CnfFixWarningText.Visibility = normal ? Visibility.Collapsed : Visibility.Visible;
        CnfFixAppliedText.Visibility = applied ? Visibility.Visible : Visibility.Collapsed;
        CnfFixInstallButton.IsEnabled = normal && idle;
        CnfFixCheckButton.IsEnabled = idle;

        if (_cnfFixNote != null) CnfFixStatusText.Text = _cnfFixNote;
        else if (_cnfFixBusy) CnfFixStatusText.Text = "Working...";
        else if (!normal) CnfFixStatusText.Text = "";
        else if (!applied) CnfFixStatusText.Text = "Not applied yet. Click Install.";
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

    /// <summary>The release's larp.exe (else the first .exe); "" when there is none.</summary>
    private static string CnfFixAssetUrl(JsonElement release)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return "";
        var fallback = "";
        foreach (var asset in assets.EnumerateArray())
        {
            var name = JsonText(asset, "name");
            var url = JsonText(asset, "browser_download_url");
            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(name, "larp.exe", StringComparison.OrdinalIgnoreCase)) return url;
            if (fallback.Length == 0) fallback = url;
        }
        return fallback;
    }

    private async Task<bool> CnfFixFetchLatestAsync()
    {
        try
        {
            var release = await GetCnfFixApiAsync("releases/latest");
            var tag = JsonText(release, "tag_name");
            var url = CnfFixAssetUrl(release);
            if (tag.Length == 0 || url.Length == 0) throw new InvalidOperationException("the newest release has no larp.exe.");
            _cnfFixLatestTag = tag;
            _cnfFixLatestUrl = url;
            return true;
        }
        catch (Exception ex)
        {
            _cnfFixLatestTag = null;
            _cnfFixLatestUrl = null;
            _cnfFixNote = "Could not read the fix releases: " + ex.Message;
            return false;
        }
    }

    private async void CnfFixCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_cnfFixBusy) return;
        _cnfFixBusy = true;
        _cnfFixNote = "Checking for updates...";
        UpdateCnfFixState();
        try
        {
            if (await CnfFixFetchLatestAsync())
                _cnfFixNote = string.Equals(_cnfFixLatestTag, _config.CnfFixTag, StringComparison.OrdinalIgnoreCase) && _config.CnfFixTag.Length > 0
                    ? $"Up to date ({_cnfFixLatestTag})."
                    : $"Latest fix: {_cnfFixLatestTag}. Click Install to apply it.";
        }
        finally
        {
            _cnfFixBusy = false;
            UpdateCnfFixState();
        }
    }

    private void CnfFixGitHub_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(CnfFixPage) { UseShellExecute = true });

    private async void CnfFixInstall_Click(object sender, RoutedEventArgs e)
    {
        if (_cnfFixLatestTag == null || _cnfFixLatestUrl == null)
        {
            _cnfFixBusy = true;
            _cnfFixNote = "Checking for updates...";
            UpdateCnfFixState();
            var ok = await CnfFixFetchLatestAsync();
            _cnfFixBusy = false;
            if (!ok) { UpdateCnfFixState(); return; }
        }
        await CnfFixInstallAsync(_cnfFixLatestTag!, _cnfFixLatestUrl!);
    }

    /// <summary>Downloads the release's larp.exe and puts it in place of CNF's bin\larp.exe.</summary>
    private async Task CnfFixInstallAsync(string tag, string url)
    {
        if (_cnfFixBusy || _cnfRunning || _cnfBusy) return;
        if (!CnfNormalRunnerInstalled)
        {
            LocBox.Show("Download the normal runner first: 1. Get the runner.", "CNF", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var temp = Path.Combine(Path.GetTempPath(), "AmericasLauncher-larp-fix.exe");
        var target = Path.Combine(CnfBinPath, "larp.exe");
        _cnfFixBusy = true;
        _cnfFixNote = "Downloading larp.exe...";
        UpdateCnfFixState();
        try
        {
            using (var resp = await NvidiaHttp.GetAsync(url, System.Net.Http.HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                await using var fs = File.Create(temp);
                await resp.Content.CopyToAsync(fs);
            }
            var head = new byte[2];
            using (var fs = File.OpenRead(temp))
                if (await fs.ReadAsync(head.AsMemory(0, 2)) < 2 || head[0] != (byte)'M' || head[1] != (byte)'Z')
                    throw new InvalidDataException("the download is not a Windows program.");

            File.Copy(temp, target, overwrite: true);
            _config.CnfFixTag = tag;
            _configService.Save(_config);
            _cnfFixNote = null;
            CnfLog($"Community fix {tag} applied: {target} was replaced.");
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
}
