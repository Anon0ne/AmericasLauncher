// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Controls;
using AmericasLauncher.Services;

namespace AmericasLauncher;

public partial class MainWindow
{
    private bool _applyingShaderHeap;

    private void AddShaderHeap(LarpCitySettingsTabs tabs)
    {
        var bin = Path.Combine(CnfFolderPath, "bin");
        var exe = Path.Combine(bin, "larp.exe");
        if (!File.Exists(exe)) return;
        var row = CnfLabel(tabs.For("shader_heap"), "NVIDIA shader heap",
            "Changes the NVIDIA driver profile for larp.exe. Windows asks for administrator access when you apply a change.");
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
        status.SetResourceReference(TextBlock.ForegroundProperty, "Text.Secondary");
        var picker = new ComboBox { MinWidth = 110 };
        if (TryFindResource("ModernComboBox") is Style style) picker.Style = style;
        foreach (var mb in new[] { 1024, 2048 })
            picker.Items.Add(new ComboBoxItem { Tag = mb, Content = $"{mb} MiB" });
        var apply = new Button { Content = "Apply", Margin = new Thickness(6, 0, 0, 0) };
        var line = new DockPanel { IsEnabled = false };
        DockPanel.SetDock(apply, Dock.Right);
        line.Children.Add(apply);
        line.Children.Add(picker);
        row.Children.Add(status);
        row.Children.Add(line);

        int? current = null;
        bool reading = false;
        async Task ReadAsync()
        {
            if (reading) return;
            reading = true;
            line.IsEnabled = false;
            status.Text = "Reading NVIDIA driver profile...";
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var lines = new ConcurrentQueue<string>();
                var code = await ProcessRunner.RunAsync(exe, "nv-profile", bin, lines.Enqueue, timeout.Token);
                var report = lines.FirstOrDefault(s => s.StartsWith("larp.exe:", StringComparison.OrdinalIgnoreCase));
                var match = Regex.Match(report ?? "", @"shader heap (\d+) MiB \(0x[0-9a-fA-F]+\)$");
                current = match.Success && int.TryParse(match.Groups[1].Value, out var mb) ? mb : null;
                var driverDefault = report?.Contains("shader heap not set (the driver's 512 MiB)", StringComparison.Ordinal) == true;
                if (code != 0 || (current == null && !driverDefault))
                {
                    status.Text = "NVIDIA shader heap unavailable.";
                    status.ToolTip = string.Join(Environment.NewLine, lines);
                    return;
                }
                status.ToolTip = report;
                status.Text = driverDefault ? "Current: driver default (512 MiB)" : $"Current: {current} MiB";
                picker.SelectedItem = picker.Items.Cast<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, current));
                apply.IsEnabled = false;
                line.IsEnabled = true;
            }
            catch (OperationCanceledException) { status.Text = "NVIDIA profile query timed out."; }
            catch (Win32Exception ex) { status.Text = ex.Message; }
            catch (IOException ex) { status.Text = ex.Message; }
            finally { reading = false; }
        }

        picker.SelectionChanged += (_, _) => apply.IsEnabled = picker.SelectedItem is ComboBoxItem { Tag: int mb } && mb != current;
        row.Loaded += async (_, _) => await ReadAsync();
        apply.Click += async (_, _) =>
        {
            if (_applyingShaderHeap || picker.SelectedItem is not ComboBoxItem { Tag: int size } || size == current) return;
            _applyingShaderHeap = true;
            line.IsEnabled = false;
            try
            {
                var start = new ProcessStartInfo(exe) { WorkingDirectory = bin, UseShellExecute = true, Verb = "runas" };
                start.ArgumentList.Add("nv-profile");
                start.ArgumentList.Add("--mb");
                start.ArgumentList.Add(size.ToString(System.Globalization.CultureInfo.InvariantCulture));
                using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start LarpCity.");
                await process.WaitForExitAsync();
                await ReadAsync();
                if (process.ExitCode != 0) status.Text += $" (command failed, exit {process.ExitCode})";
                else if (current == size) status.Text += " — applies on next game start.";
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { await ReadAsync(); }
            catch (Exception ex) { status.Text = ex.Message; line.IsEnabled = true; }
            finally { _applyingShaderHeap = false; }
        };
    }
}
