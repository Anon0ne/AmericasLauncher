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
    /// Install old: shows the three bundled versions, then every other release of the Darner releases page.
    /// Clicking one downloads its darner.exe into a folder the user picks.
    /// </summary>
    private async Task ShowNvidiaOldReleasesAsync()
    {
        if (_nvidiaBusy || _nvidiaRunning) return;

        _nvidiaBusy = true;
        UpdateNvidiaState();
        NvidiaStatusText.Text = "Loading releases...";
        List<(string Tag, string Url)> releases;
        string? warning;
        try
        {
            (releases, warning) = await GetNvidiaLinksAsync();
        }
        finally
        {
            _nvidiaBusy = false;
            UpdateNvidiaState();
        }
        if (warning != null)
            LocBox.Show("Could not load the other releases from the release page: " + warning, "Install old", MessageBoxButton.OK, MessageBoxImage.Warning);

        var win = NewDialog("Install an older version", 520, 560);
        var list = new StackPanel();
        foreach (var (tag, url) in releases)
        {
            var installed = string.Equals(tag, _config.NvidiaTag, StringComparison.OrdinalIgnoreCase);
            var label = tag.Contains("test", StringComparison.OrdinalIgnoreCase) ? tag + "  (experimental)" : tag;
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
        win.Content = DialogLayout(new UIElement[] { Txt("Choose a release of darner.exe to download:", 14, "#F8FAFC"), scroll }, close);
        win.ShowDialog();
    }
}
