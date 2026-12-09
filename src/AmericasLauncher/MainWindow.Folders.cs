// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AmericasLauncher.Models;
using AmericasLauncher.Services;
using Microsoft.Win32;

namespace AmericasLauncher;

// Folders page: one section per runner with the folder it uses, Add local folder and Move folder.
// Move folder is only enabled when the folder exists. Adding a folder makes it the place updates and saves use from then on.
public partial class MainWindow
{
    private void RefreshFoldersPage()
    {
        if (FoldersPanel == null) return;
        FoldersPanel.Children.Clear();

        var cnfRunners = new[]
        {
            (CnfRunner.Original, "Original CNF"),
            (CnfRunner.Community, "Larpcity (Community)"),
            (CnfRunner.Amd, "Larp-AMD"),
        };
        foreach (var (runner, title) in cnfRunners)
        {
            var r = runner;
            var folder = CnfFolderOf(r);
            AddFolderSection(title, folder, CnfBuildInfo(folder),
                () => { CnfActive = r; UpdateCnfState(); CnfCheckFolder_Click(this, new RoutedEventArgs()); Refresh(); },
                () => { CnfActive = r; UpdateCnfState(); CnfMoveFolder_Click(this, new RoutedEventArgs()); Refresh(); });
        }

        AddFolderSection("Darner", _config.NvidiaFolder, null,
            () => { NvidiaChangeFolder_Click(this, new RoutedEventArgs()); Refresh(); },
            () => MoveRunnerExe(_config.NvidiaFolder, "darner.exe", f => _config.NvidiaFolder = f));

        AddFolderSection("FoxHound", FoxHoundRoot, null,
            () =>
            {
                var picked = PickFolder("Choose the folder for FoxHound", FoxHoundRoot);
                if (picked == null) return;
                FoxHoundFolderOverride = picked;
                _config.FoxHoundFolder = picked;
                _configService.Save(_config);
                UpdateFoxHoundState();
                Refresh();
            },
            MoveFoxHoundFolder);

        AddFolderSection("ReVIctory", _config.ReVIctoryFolder, null,
            () =>
            {
                var picked = PickFolder("Choose the folder with your game files and victory.exe", _config.ReVIctoryFolder);
                if (picked == null) return;
                _config.ReVIctoryFolder = picked;
                _configService.Save(_config);
                UpdateReVIctoryState();
                Refresh();
            },
            () => MoveRunnerExe(_config.ReVIctoryFolder, "victory.exe", f => _config.ReVIctoryFolder = f));

        void Refresh() => Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(RefreshFoldersPage));
    }

    /// <summary>The folder a CNF runner uses: its override, or its default folder.</summary>
    private static string CnfFolderOf(CnfRunner runner) => runner switch
    {
        CnfRunner.Community => CnfCommunityFolder,
        CnfRunner.Amd => CnfAmdFolder,
        _ => string.IsNullOrWhiteSpace(CnfFolderOverride) ? CnfDefaultFolder : CnfFolderOverride,
    };

    /// <summary>BUILD.txt's first line when the folder has one; otherwise a note that the folder was added by hand.</summary>
    private static string CnfBuildInfo(string folder)
    {
        if (!Directory.Exists(folder)) return "";
        var buildFile = Path.Combine(folder, "BUILD.txt");
        if (!File.Exists(buildFile)) return "No BUILD.txt found: added manually.";
        try
        {
            var first = File.ReadLines(buildFile).FirstOrDefault()?.Trim();
            return string.IsNullOrEmpty(first) ? "BUILD.txt is empty: added manually." : "Build: " + first;
        }
        catch
        {
            return "BUILD.txt could not be read: added manually.";
        }
    }

    private void AddFolderSection(string title, string folder, string? info, Action add, Action move)
    {
        var exists = !string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder);
        var card = new StackPanel();
        card.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Hex("#F8FAFC") });

        var where = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
        if (exists)
        {
            where.Text = "Folder: " + folder;
            where.Foreground = Hex("#94A3B8");
        }
        else
        {
            where.Text = "Folder not found" + (string.IsNullOrWhiteSpace(folder) ? "." : ": " + folder);
            where.Foreground = Hex("#FACC15");
        }
        card.Children.Add(where);

        if (exists && !string.IsNullOrEmpty(info))
            card.Children.Add(new TextBlock { Text = info, FontSize = 12.5, Foreground = Hex("#CBD5E1"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });

        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        var addButton = new Button { Content = Localizer.T("Add local folder"), Style = (Style)FindResource("SecondaryButton"), Margin = new Thickness(0, 0, 8, 0) };
        addButton.Click += (_, _) => add();
        var moveButton = new Button { Content = Localizer.T("Move folder"), Style = (Style)FindResource("SecondaryButton"), IsEnabled = exists, Margin = new Thickness(0, 0, 8, 0) };
        moveButton.Click += (_, _) => move();
        var openButton = new Button { Content = Localizer.T("Open folder"), Style = (Style)FindResource("SecondaryButton"), IsEnabled = exists };
        openButton.Click += (_, _) => Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
        buttons.Children.Add(addButton);
        buttons.Children.Add(moveButton);
        buttons.Children.Add(openButton);
        card.Children.Add(buttons);

        FoldersPanel.Children.Add(new Border
        {
            Background = Hex("#212838"), BorderBrush = Hex("#2E3A52"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(20), Margin = new Thickness(0, 0, 12, 12),
            Child = card
        });
    }

    private static string? PickFolder(string title, string current)
    {
        var dlg = new OpenFolderDialog
        {
            Title = Localizer.T(title),
            InitialDirectory = Directory.Exists(current) ? current : ""
        };
        if (dlg.ShowDialog() != true || string.IsNullOrWhiteSpace(dlg.FolderName)) return null;
        return dlg.FolderName;
    }

    /// <summary>Moves one runner exe (darner.exe, victory.exe) to a folder the user picks. Other game files stay where they are.</summary>
    private void MoveRunnerExe(string source, string exeName, Action<string> setFolder)
    {
        if (string.IsNullOrWhiteSpace(source) || !Directory.Exists(source)) return;
        var target = PickFolder("Choose the new folder", source);
        if (target == null || string.Equals(target.TrimEnd('\\'), source.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
        var from = Path.Combine(source, exeName);
        var to = Path.Combine(target, exeName);
        try
        {
            if (File.Exists(from))
            {
                if (File.Exists(to))
                {
                    LocBox.Show($"{exeName} already exists in that folder. Remove it or pick another folder.", "Folders", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                File.Move(from, to);
            }
        }
        catch (Exception ex)
        {
            LocBox.Show("Could not move the file: " + ex.Message, "Folders", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        setFolder(target);
        _configService.Save(_config);
        UpdateNvidiaState();
        UpdateReVIctoryState();
        RefreshFoldersPage();
    }

    /// <summary>Moves everything in FoxHound's folder (its exe and files) to a folder the user picks.</summary>
    private void MoveFoxHoundFolder()
    {
        if (_foxBusy) return;
        var source = FoxHoundRoot;
        if (!Directory.Exists(source)) return;
        var target = PickFolder("Choose the new folder for FoxHound", source);
        if (target == null || string.Equals(target.TrimEnd('\\'), source.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            foreach (var file in Directory.GetFiles(source))
                File.Move(file, Path.Combine(target, Path.GetFileName(file)));
            foreach (var dir in Directory.GetDirectories(source))
                Directory.Move(dir, Path.Combine(target, Path.GetFileName(dir)));
        }
        catch (Exception ex)
        {
            LocBox.Show("Could not move everything: " + ex.Message, "Folders", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        FoxHoundFolderOverride = target;
        _config.FoxHoundFolder = target;
        _configService.Save(_config);
        UpdateFoxHoundState();
        RefreshFoldersPage();
    }
}
