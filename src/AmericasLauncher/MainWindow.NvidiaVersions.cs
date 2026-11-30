// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Services;

namespace AmericasLauncher;

public partial class MainWindow
{
    private static string JsonText(System.Text.Json.JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() ?? "" : "";

    /// <summary>
    /// Install old: lists the releases of the Nvidia - VIctory runner (github.com/trustno1-coder/VIctory-NVIDIA/releases) that
    /// have a victory.exe, and downloads the one that is clicked into a folder the user picks.
    /// </summary>
    private async Task ShowNvidiaOldReleasesAsync()
    {
        if (_nvidiaBusy || _nvidiaRunning) return;

        var releases = new List<(string Tag, string Label, string Url)>();
        _nvidiaBusy = true;
        UpdateNvidiaState();
        NvidiaStatusText.Text = "Loading releases...";
        try
        {
            using var resp = await NvidiaHttp.GetAsync($"https://api.github.com/repos/{NvidiaRepo}/releases?per_page=50");
            resp.EnsureSuccessStatusCode();
            using var doc = System.Text.Json.JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            foreach (var rel in doc.RootElement.EnumerateArray())
            {
                if (rel.TryGetProperty("draft", out var draft) && draft.ValueKind == System.Text.Json.JsonValueKind.True) continue;
                var tag = JsonText(rel, "tag_name");
                var name = JsonText(rel, "name");
                string url = "";
                if (rel.TryGetProperty("assets", out var assets) && assets.ValueKind == System.Text.Json.JsonValueKind.Array)
                    foreach (var asset in assets.EnumerateArray())
                        if (string.Equals(JsonText(asset, "name"), "victory.exe", StringComparison.OrdinalIgnoreCase))
                            url = JsonText(asset, "browser_download_url");
                if (tag.Length == 0 || url.Length == 0) continue;
                releases.Add((tag, name.Length > 0 ? name : tag, url));
            }
        }
        catch (Exception ex)
        {
            LocBox.Show("Could not load the releases: " + ex.Message, "Install old", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        finally
        {
            _nvidiaBusy = false;
            UpdateNvidiaState();
        }

        if (releases.Count == 0)
        {
            LocBox.Show("No releases with a victory.exe were found.", "Install old", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var win = NewDialog("Install an older version", 520, 560);
        var list = new StackPanel();
        foreach (var (tag, label, url) in releases)
        {
            var installed = string.Equals(tag, _config.NvidiaTag, StringComparison.OrdinalIgnoreCase);
            var button = new Button
            {
                Content = installed ? $"{label}  (installed)" : label,
                Style = (Style)FindResource("SecondaryButton"),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 0, 0, 6),
                ToolTip = tag
            };
            button.Click += async (_, _) =>
            {
                win.Close();
                await NvidiaInstallAsync(tag, url);
            };
            list.Children.Add(button);
        }
        var scroll = new ScrollViewer { Content = list, Height = 410, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var close = new Button { Content = "Close", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 8, 18, 8), IsCancel = true };
        win.Content = DialogLayout(new UIElement[] { Txt("Choose a release of victory.exe to download:", 14, "#F8FAFC"), scroll }, close);
        win.ShowDialog();
    }
}
