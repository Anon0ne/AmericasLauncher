// SPDX-License-Identifier: GPL-2.0-only
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AmericasLauncher.Controls;

/// <summary>Placement follows LarpCity's F10 settings/look.rs. Values still come from the installed runner.</summary>
internal sealed class LarpCitySettingsTabs
{
    private static readonly (string Tab, string Section, string Keys)[] Layout =
    [
        ("Display", "Output", "monitor console display_mode resolution frame_rate sync_interval stretch"),
        ("Display", "Picture", "gamma exposure"),
        ("Display", "HDR10", "hdr"),
        ("Display", "Language", "language"),
        ("Display", "Menu", "style see text"),
        ("Display", "Other", ""),
        ("Controls", "Mouse", "enabled sensitivity mouse_sensitivity ads_sensitivity invert_y wheel_invert lmb_melee stick_drag_range walk_scale"),
        ("Controls", "Camera", "first_person vehicle_auto_center"),
        ("Controls", "Vehicle", "keyboard_driving flight_mouse"),
        ("Controls", "Controller", "controls prompts ds_triggers ds_trigger_strength ds_lightbar ds_haptics haptics_gain"),
        ("Controls", "Bindings", "profile"),
        ("HUD and stats", "On-screen indicators", "advisor"),
        ("HUD and stats", "Performance panels", "perf_overlay panel_corner panel_scale panel_opacity panel_color"),
        ("HUD and stats", "Small panel", "panel_small_detail"),
        ("Memory", "Memory budgets", "stream_budget card_budget shader_heap nvapi_cvv"),
        ("Memory", "Pipeline cache", ""),
        ("Upscaling", "Upscaler", "upscaler scaling_mode upscaler_mode upscaler_sharpening"),
        ("Upscaling", "Detail", "taa texture_detail"),
        ("Frames", "Frame generation", "frame_generation frame_generator fg_backend"),
        ("Frames", "Compatibility mods", "mfg_unlocker"),
        ("Frames", "Latency", "reflex"),
        ("Frames", "Motion blur", "motion_blur motion_blur_limit motion_blur_scale"),
        ("Quality", Untested, ""),
        ("Shadows", Untested, ""),
        ("Textures", Untested, ""),
        ("Water and volumetrics", Untested, "")
    ];
    private const string Untested = "Untested: read by the title, their effect here is not known";
    private readonly Dictionary<(string Tab, string Section, string Key), WrapPanel> _panels = new();

    public Panel For(string key, string source = "")
    {
        var (tab, section) = Place(key.ToLowerInvariant(), source);
        var id = (tab, section, key);
        if (!_panels.TryGetValue(id, out var panel)) _panels[id] = panel = new WrapPanel();
        return panel;
    }

    private static (string Tab, string Section) Place(string key, string source)
    {
        if (source == "untested")
        {
            if (key.Contains("shadow") || key.StartsWith("rt_", StringComparison.Ordinal)) return ("Shadows", Untested);
            if (key.StartsWith("water", StringComparison.Ordinal) || key.StartsWith("volumetrics", StringComparison.Ordinal))
                return ("Water and volumetrics", Untested);
            if (key.StartsWith("tex_", StringComparison.Ordinal) || key.Contains("lod") || key.Contains("texture")
                || key.Contains("mip") || key.Contains("cull") || key.Contains("decoration") || key == "object_detail_distance")
                return ("Textures", Untested);
            return ("Quality", Untested);
        }
        if (source == "layer") return ("Memory", "Pipeline cache");
        foreach (var (tab, section, keys) in Layout)
            if (keys.Split(' ').Contains(key)) return (tab, section);
        return source == "bindings" ? ("Controls", "Bindings") : ("Display", "Other");
    }

    public void Render(TabControl tabs, string? selected)
    {
        foreach (var group in Layout.GroupBy(row => row.Tab))
        {
            var content = new StackPanel();
            foreach (var (_, section, keys) in group)
            {
                var order = keys.Split(' ');
                var items = _panels.Where(p => p.Key.Tab == group.Key && p.Key.Section == section)
                    .OrderBy(p => Array.IndexOf(order, p.Key.Key)).Select(p => p.Value);
                var rows = new WrapPanel();
                foreach (var panel in items)
                {
                    var children = panel.Children.Cast<UIElement>().ToList();
                    panel.Children.Clear();
                    foreach (var child in children) rows.Children.Add(child);
                }
                if (rows.Children.Count == 0) continue;
                if (section == "Bindings")
                {
                    // Long list of keys: a collapsed expander, closed on first open.
                    // The header is a white TextBlock: a string header takes the theme's dark text color.
                    content.Children.Add(new Expander
                    {
                        Header = new TextBlock { Text = section, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White },
                        IsExpanded = false, Margin = new Thickness(0, 10, 0, 6),
                        Foreground = Brushes.White, Content = rows,
                    });
                    continue;
                }
                content.Children.Add(new TextBlock { Text = section, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 6) });
                content.Children.Add(rows);
            }
            if (content.Children.Count == 0) continue;
            var tab = new TabItem { Header = group.Key, Tag = group.Key, Content = content };
            tabs.Items.Add(tab);
            if (group.Key == selected) tabs.SelectedItem = tab;
        }
        if (tabs.SelectedIndex < 0 && tabs.Items.Count > 0) tabs.SelectedIndex = 0;
    }
}
