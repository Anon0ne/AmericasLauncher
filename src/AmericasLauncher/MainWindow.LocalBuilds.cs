// SPDX-License-Identifier: GPL-2.0-only
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Services;

namespace AmericasLauncher;

public partial class MainWindow
{
    private bool _localBuildLaunching;

    private void RefreshLocalBuilds()
    {
        string? selected = (LocalBuildsList.SelectedItem as LocalBuild)?.ScriptPath;
        LocalBuildsFolder.Text = CnfOriginalFolder;
        try
        {
            var builds = LocalBuildCatalog.Discover(CnfOriginalFolder);
            LocalBuildsList.ItemsSource = builds;
            LocalBuildsList.SelectedItem = builds.FirstOrDefault(build =>
                string.Equals(build.ScriptPath, selected, StringComparison.OrdinalIgnoreCase)) ?? builds.FirstOrDefault();
            LocalBuildsStatus.Text = builds.Count == 0 ? "No Series S or Series X launchers found in this folder." : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LocalBuildsList.ItemsSource = null;
            LocalBuildsStatus.Text = $"Could not read the launcher folder. {ex.Message}";
        }
        UpdateLocalBuildLaunchButton();
    }

    private void LocalBuildsRefresh_Click(object sender, RoutedEventArgs e) => RefreshLocalBuilds();

    private void LocalBuildsList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        UpdateLocalBuildLaunchButton();

    private void UpdateLocalBuildLaunchButton()
    {
        if (LocalBuildLaunchButton == null)
            return;
        var build = LocalBuildsList.SelectedItem as LocalBuild;
        LocalBuildLaunchButton.Content = build?.RequiresAdministrator == true ? "Launch as administrator" : "Launch";
        LocalBuildLaunchButton.IsEnabled = build != null && !_localBuildLaunching;
    }

    private async void LocalBuildLaunch_Click(object sender, RoutedEventArgs e)
    {
        if (_localBuildLaunching || LocalBuildsList.SelectedItem is not LocalBuild build)
            return;

        _localBuildLaunching = true;
        UpdateLocalBuildLaunchButton();
        LocalBuildsStatus.Text = "Starting…";
        try
        {
            LocalBuildsStatus.Text = await Task.Run(() =>
            {
                if (LarpIsRunning())
                    return "Quit the running LARP game before switching builds.";
                if (!File.Exists(build.ScriptPath))
                    return "The selected launcher is missing. Refresh the list and try again.";
                using var process = Process.Start(new ProcessStartInfo(build.ScriptPath)
                {
                    WorkingDirectory = Path.GetDirectoryName(build.ScriptPath)!,
                    UseShellExecute = true,
                    Verb = build.RequiresAdministrator ? "runas" : "open"
                });
                return $"Started {build.Name}.";
            });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            LocalBuildsStatus.Text = "The administrator prompt was canceled.";
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException)
        {
            LocalBuildsStatus.Text = $"Could not start the selected launcher. {ex.Message}";
        }
        finally
        {
            _localBuildLaunching = false;
            UpdateLocalBuildLaunchButton();
        }
    }

    private static bool LarpIsRunning()
    {
        var processes = Process.GetProcesses();
        try
        {
            return processes.Any(process =>
                process.ProcessName.Equals("larp", StringComparison.OrdinalIgnoreCase)
                || process.ProcessName.StartsWith("larp-", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }
    }
}
