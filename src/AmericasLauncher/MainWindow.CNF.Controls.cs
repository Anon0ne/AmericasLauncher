// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AmericasLauncher.Controls;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

public partial class MainWindow
{
    private void AddLarpCityControls(string title, LarpCitySettingsTabs tabs)
    {
        var root = Path.Combine(CnfFolderPath, "controls.ini");
        var file = new[] { root, Path.Combine(CnfFolderPath, "data", "7952987A", "controls.ini"),
            Path.Combine(CnfFolderPath, "bin", "controls.ini"), Path.Combine(title, "controls.ini") }.FirstOrDefault(File.Exists) ?? root;
        var example = Path.Combine(CnfFolderPath, "controls.example.ini");
        var active = ReadCnfRows(file);
        var samples = ReadCnfRows(example);
        var bindings = new LarpCityBindings(active);
        var profile = LarpCitySettings.Choice("profile", "Controls profile",
            "Classic PC and Modern PC replace the bindings. Custom keeps the current bindings. Sensitivity and other options are preserved.",
            "classic", "modern", "custom");
        bool syncingProfile = false;
        var profilePicker = AddChoice(tabs.For("profile"), profile, bindings.Profile, choice =>
        {
            if (syncingProfile) return;
            bindings.Save(file, choice);
            LoadCnfSettings();
        });

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "profile" };
        foreach (var action in LarpCityBindings.Actions)
        {
            seen.Add(action.Key);
            seen.UnionWith(action.Aliases);
            AddBinding(tabs.For(action.Key, "bindings"), action.Label, action.Key, bindings.Value(action), value =>
            {
                bindings.Save(file, "custom", action, value);
                bindings = new LarpCityBindings(ReadCnfRows(file));
                syncingProfile = true;
                try { profilePicker.SelectedItem = profilePicker.Items.Cast<ComboBoxItem>().Single(i => Equals(i.Tag, "custom")); }
                finally { syncingProfile = false; }
            });
        }

        (string Key, string Label, string Default)[] options =
        [
            ("enabled", "Enable mouse and keyboard", ""), ("sensitivity", "Mouse sensitivity", "1"),
            ("invert_y", "Invert mouse Y axis", ""), ("wheel_invert", "Invert mouse wheel", ""),
            ("vehicle_auto_center", "Auto-center the camera when driving", ""), ("keyboard_driving", "Keyboard driving", ""),
            ("walk_scale", "Walking speed", "0.4"), ("lmb_melee", "Left-click melee", ""),
            ("ads_sensitivity", "Aim-down-sights sensitivity", "1"), ("stick_drag_range", "Stick drag range", "400"),
            ("flight_mouse", "Mouse flight controls", "")
        ];
        seen.Add("mouse_sensitivity");
        foreach (var (key, label, fallback) in options)
        {
            seen.Add(key);
            var row = active.LastOrDefault(r => r.Key.Equals(key, StringComparison.OrdinalIgnoreCase) && r.Value.Length > 0);
            if (key == "sensitivity")
                row ??= active.LastOrDefault(r => r.Key.Equals("mouse_sensitivity", StringComparison.OrdinalIgnoreCase) && r.Value.Length > 0);
            var iniKey = row?.Key ?? key;
            var expected = row?.Value;
            void Save(string value)
            {
                CnfIni.Update(file, text =>
                {
                    var stored = CnfIni.Rows(text).LastOrDefault(r => r.Key.Equals(iniKey, StringComparison.OrdinalIgnoreCase) && r.Value.Length > 0)?.Value;
                    if (stored != expected) throw new IOException("The control changed on disk. Reopen settings.");
                    return CnfIni.ReplaceFlatValues(text, new(StringComparer.OrdinalIgnoreCase) { [iniKey] = value.Length > 0 ? value : null });
                });
                expected = value.Length > 0 ? value : null;
            }
            var hint = key == "enabled" ? "Used when Input mode is Auto." : $"controls.ini ({key})";
            var target = tabs.For(key, "bindings");
            if (LarpCitySettings.IsControlSwitch(key))
            {
                (string, string)[] states = key == "vehicle_auto_center"
                    ? [("", "Runner default"), ("1", "On"), ("auto", "Auto"), ("0", "Off")]
                    : [("", "Runner default"), ("0", "Off"), ("1", "On")];
                AddChoice(target, new(key, label, hint, states), LarpCitySettings.ControlSwitchValue(key, row?.Value), Save);
            }
            else if (LarpCitySettings.ControlNumbers(key) is { } range)
            {
                AddField(target, label, hint, row?.Value is { Length: > 0 } v ? v : fallback, input =>
                {
                    if (!float.TryParse(input, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
                        || !float.IsFinite(n) || n < range.Min || n > range.Max)
                        throw new ArgumentException($"Enter {label.ToLowerInvariant()} from {range.Min} to {range.Max}.");
                    Save(input);
                }, range.Presets);
            }
        }

        // Keep package-specific and future entries available even when their actions have no built-in label.
        foreach (var group in active.Concat(samples).Where(r => !seen.Contains(r.Key)).GroupBy(r => r.Key, StringComparer.OrdinalIgnoreCase))
        {
            var key = group.Key;
            var saved = active.LastOrDefault(r => r.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            var sample = samples.LastOrDefault(r => r.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            var save = CnfWriter(file, saved?.Section ?? "", saved?.Key ?? key, saved?.Value, StringComparison.OrdinalIgnoreCase);
            var value = saved?.Value ?? sample?.Value ?? "";
            var label = key.Replace('_', ' ');
            if (LarpCitySettings.HasBindingExample(sample?.Value ?? ""))
                AddBinding(tabs.For(key, "bindings"), label, key, value, save);
            else AddField(tabs.For(key, "bindings"), label, $"controls.ini ({key})", value, save);
        }
    }

    private void AddBinding(Panel parent, string label, string key, string value, Action<string> save)
    {
        var row = CnfLabel(parent, label, $"controls.ini ({key}). Record one key or mouse button, type comma-separated alternatives, or enter none to clear.");
        var line = new DockPanel();
        var box = new TextBox { Text = value, VerticalContentAlignment = VerticalAlignment.Center };
        var record = new Button { Content = "Record", ToolTip = "Press a key or mouse button. Esc cancels." };
        var apply = new Button { Content = "Save" };
        foreach (var button in new[] { apply, record })
        {
            button.Margin = new Thickness(4, 0, 0, 0);
            button.Padding = new Thickness(6, 2, 6, 2);
            DockPanel.SetDock(button, Dock.Right);
            line.Children.Add(button);
        }
        line.Children.Add(box);
        row.Children.Add(line);

        bool listening = false;
        void Finish(string? token = null)
        {
            listening = false;
            record.Content = "Record";
            if (record.IsMouseCaptured) record.ReleaseMouseCapture();
            if (token != null) box.Text = token;
        }
        record.Click += (_, _) =>
        {
            record.Focus();
            listening = true;
            record.CaptureMouse();
            record.Content = "Press input…";
        };
        record.LostKeyboardFocus += (_, _) => Finish();
        record.LostMouseCapture += (_, _) => { if (listening) Finish(); };
        record.Unloaded += (_, _) => Finish();
        record.PreviewKeyDown += (_, e) =>
        {
            if (!listening) return;
            e.Handled = true;
            if (e.IsRepeat) return;
            var keyPressed = e.Key == Key.System ? e.SystemKey : e.Key;
            if (keyPressed == Key.Escape) { Finish(); return; }
            var vk = KeyInterop.VirtualKeyFromKey(keyPressed);
            if (vk is > 0 and <= 255) Finish(LarpCityBindings.Token(vk));
        };
        record.PreviewMouseDown += (_, e) =>
        {
            if (!listening) return;
            e.Handled = true;
            Finish(e.ChangedButton switch
            {
                MouseButton.Left => "MOUSE1", MouseButton.Right => "MOUSE2", MouseButton.Middle => "MOUSE3",
                MouseButton.XButton1 => "MOUSE4", MouseButton.XButton2 => "MOUSE5", _ => null
            });
        };
        apply.Click += (_, _) => TryCnfSave(() =>
        {
            var input = box.Text.Trim();
            LarpCityBindings.Validate(input);
            save(input);
        });
    }
}
