// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace AmericasLauncher;

/// <summary>
/// The ReVIctory settings (Settings card). They are the same keys the ReVIctory launcher keeps:
/// launcher.txt (Display and Output, Upscaling and Quality, Game and Cache) and overlay.txt (the frame cap, the
/// upscaler tier and version, frame generation), in %LOCALAPPDATA%\revictory. A change is written at once, one key
/// at a time, so the rest of those files is left as it is.
/// </summary>
public partial class MainWindow
{
    private bool _reviLoading;

    private static string ReVIctoryFile(string name) => Path.Combine(ReVIctoryLocalFolder, name);

    private static Dictionary<string, string> ReVIctoryReadKeys(string path)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(path)) return values;
        foreach (var line in File.ReadAllLines(path))
        {
            var eq = line.IndexOf('=');
            if (eq > 0) values[line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        return values;
    }

    /// <summary>Sets one key, keeping every other line (the same as the launcher's own writer).</summary>
    private static void ReVIctorySetKey(string name, string key, string value)
    {
        var path = ReVIctoryFile(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var lines = File.Exists(path)
            ? File.ReadAllLines(path).Where(l => l.IndexOf('=') < 0 || l[..l.IndexOf('=')].Trim() != key).ToList()
            : new List<string>();
        lines.Add($"{key}={value}");
        File.WriteAllLines(path, lines);
    }

    private void ReVIctoryShowTab(int tab)
    {
        ReVDisplayPanel.Visibility = tab == 0 ? Visibility.Visible : Visibility.Collapsed;
        ReVUpscalePanel.Visibility = tab == 1 ? Visibility.Visible : Visibility.Collapsed;
        ReVGamePanel.Visibility = tab == 2 ? Visibility.Visible : Visibility.Collapsed;
        // The tab we are on is blue; the others are the plain buttons.
        var blue = (Style)FindResource("PatriotBlueButton");
        var plain = (Style)FindResource("SecondaryButton");
        ReVTabDisplay.Style = tab == 0 ? blue : plain;
        ReVTabUpscale.Style = tab == 1 ? blue : plain;
        ReVTabGame.Style = tab == 2 ? blue : plain;
    }

    private void ReVTab_Click(object sender, RoutedEventArgs e) =>
        ReVIctoryShowTab(int.Parse((string)((FrameworkElement)sender).Tag));

    /// <summary>Shows the saved values; a key that is not saved shows the launcher's default.</summary>
    private void LoadReVIctorySettings()
    {
        if (ReVDisplayPanel == null) return;
        _reviLoading = true;
        try
        {
            var launcher = ReVIctoryReadKeys(ReVIctoryFile("launcher.txt"));
            var overlay = ReVIctoryReadKeys(ReVIctoryFile("overlay.txt"));
            bool On(Dictionary<string, string> d, string k, bool unset) => d.TryGetValue(k, out var v) ? v == "1" : unset;

            NvSelectTag(ReVOutputBox, launcher.GetValueOrDefault("output", ""), "");
            ReVUltrawideCheck.IsChecked = On(launcher, "ultrawide", false);
            NvSelectTag(ReVCapBox, overlay.GetValueOrDefault("frame_interval_ms", "33.333"), "33.333");
            ReVBorderlessCheck.IsChecked = On(launcher, "borderless", false);
            NvSelectTag(ReVConsoleBox, On(launcher, "series_s", false) ? "series-s" : "series-x", "series-x");

            NvSelectTag(ReVTierBox, overlay.GetValueOrDefault("fsr_profile", "off"), "off");
            var dlss = On(launcher, "dlss", false);
            NvSelectTag(ReVEngineBox, dlss ? "dlss" : overlay.GetValueOrDefault("fsr_version", "4") == "3" ? "fsr3" : "fsr4", "fsr4");
            ReVFrameGenCheck.IsChecked = On(overlay, "fsr_framegen", false);
            NvSelectTag(ReVGenByBox, launcher.GetValueOrDefault("dlss_fg", "0"), "0");
            ReVRtCheck.IsChecked = On(launcher, "ray_tracing", false);
            ReVPcQualityCheck.IsChecked = On(launcher, "pc_quality", true);

            ReVSkipIntroCheck.IsChecked = On(launcher, "skip_intro", false);
            ReVPrepareCheck.IsChecked = On(launcher, "prepare", false);
            NvSelectTag(ReVPromptsBox, launcher.GetValueOrDefault("prompts", ""), "");
            ReVPhoneCheck.IsChecked = On(launcher, "phone_youtube", false);
        }
        finally
        {
            _reviLoading = false;
        }
    }

    /// <summary>Writes the one key a control stands for, at once.</summary>
    private void ReVControl_Changed(object sender, RoutedEventArgs e)
    {
        if (_reviLoading || ReVDisplayPanel == null) return;
        var fe = (FrameworkElement)sender;
        var tag = (string)fe.Tag;
        string Selected(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        string Bit(bool? on) => on == true ? "1" : "0";
        try
        {
            switch (tag)
            {
                case "output": ReVIctorySetKey("launcher.txt", "output", Selected(ReVOutputBox)); break;
                case "ultrawide": ReVIctorySetKey("launcher.txt", "ultrawide", Bit(ReVUltrawideCheck.IsChecked)); break;
                case "cap": ReVIctorySetKey("overlay.txt", "frame_interval_ms", Selected(ReVCapBox)); break;
                case "borderless": ReVIctorySetKey("launcher.txt", "borderless", Bit(ReVBorderlessCheck.IsChecked)); break;
                case "console": ReVIctorySetKey("launcher.txt", "series_s", Selected(ReVConsoleBox) == "series-s" ? "1" : "0"); break;
                case "tier": ReVIctorySetKey("overlay.txt", "fsr_profile", Selected(ReVTierBox)); break;
                case "engine":
                    var engine = Selected(ReVEngineBox);
                    ReVIctorySetKey("launcher.txt", "dlss", engine == "dlss" ? "1" : "0");
                    if (engine != "dlss") ReVIctorySetKey("overlay.txt", "fsr_version", engine == "fsr3" ? "3" : "4");
                    break;
                case "framegen": ReVIctorySetKey("overlay.txt", "fsr_framegen", Bit(ReVFrameGenCheck.IsChecked)); break;
                case "genby": ReVIctorySetKey("launcher.txt", "dlss_fg", Selected(ReVGenByBox)); break;
                case "raytracing": ReVIctorySetKey("launcher.txt", "ray_tracing", Bit(ReVRtCheck.IsChecked)); break;
                case "pcquality": ReVIctorySetKey("launcher.txt", "pc_quality", Bit(ReVPcQualityCheck.IsChecked)); break;
                case "skipintro": ReVIctorySetKey("launcher.txt", "skip_intro", Bit(ReVSkipIntroCheck.IsChecked)); break;
                case "prepare": ReVIctorySetKey("launcher.txt", "prepare", Bit(ReVPrepareCheck.IsChecked)); break;
                case "prompts": ReVIctorySetKey("launcher.txt", "prompts", Selected(ReVPromptsBox)); break;
                case "phone": ReVIctorySetKey("launcher.txt", "phone_youtube", Bit(ReVPhoneCheck.IsChecked)); break;
            }
        }
        catch (Exception ex)
        {
            ReVIctoryLog("Could not save the setting: " + ex.Message);
        }
    }
}
