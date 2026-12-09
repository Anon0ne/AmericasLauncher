// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace AmericasLauncher.Services;

internal static class LarpPullRequestBuilder
{
    internal const string Repository = "https://github.com/larpcity/larp";
    private const string WindowsTarget = "x86_64-pc-windows-msvc";

    internal static bool IsRuntime(string folder) =>
        File.Exists(Path.Combine(folder, "bin", "larp.exe"))
        && File.Exists(Path.Combine(folder, "bin", "launch.ps1"))
        && File.Exists(Path.Combine(folder, "series-s.cmd"))
        && File.Exists(Path.Combine(folder, "series-x.cmd"))
        && File.Exists(Path.Combine(folder, "game-dir.txt"));

    internal static string Build(int number, string runtime, string launcherFolder, string logPath, IProgress<string> progress)
    {
        if (number <= 0 || !IsRuntime(runtime))
            throw new InvalidOperationException("Select a configured Windows LARP release folder.");

        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
        using var log = new StreamWriter(logPath) { AutoFlush = true };
        var work = Path.Combine(launcherFolder, "pr-builds", Path.GetFileNameWithoutExtension(logPath));
        var source = Path.Combine(work, "src");
        Directory.CreateDirectory(source);
        progress.Report($"Fetching LARP PR #{number}…");
        Run(source, log, "git", "init", "--quiet");
        Run(source, log, "git", "fetch", "--no-tags", "--depth=1", Repository + ".git", $"refs/pull/{number}/head");
        string revision = Run(source, log, "git", "rev-parse", "--verify", "FETCH_HEAD^{commit}").Trim();
        if (revision.Length != 40 || !revision.All(Uri.IsHexDigit))
            throw new InvalidOperationException("Git did not return a valid PR commit.");

        var runtimeKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(runtime).ToUpperInvariant())));
        string label = $"pr-{number}-{revision[..12]}-{runtimeKey[..8].ToLowerInvariant()}";
        var installed = Path.Combine(launcherFolder, "pr-builds", label);
        if (!IsRuntime(installed))
        {
            Run(source, log, "git", "checkout", "--quiet", "--detach", revision);
            Run(source, log, "git", "submodule", "update", "--init", "--recursive", "--depth=1");
            progress.Report($"Compiling PR #{number} at {revision[..12]}…");
            var cargo = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cargo", "bin", "cargo.exe");
            Run(source, log, File.Exists(cargo) ? cargo : "cargo", "build", "--locked", "--release",
                "--target", WindowsTarget, "--target-dir", "target", "-p", "larp");

            string exe = Path.Combine(source, "target", WindowsTarget, "release", "larp.exe");
            if (!File.Exists(exe))
                throw new InvalidOperationException("Cargo did not produce a Windows larp.exe.");
            progress.Report($"Preparing the local PR #{number} launchers…");
            var staged = Path.Combine(work, "runtime");
            CopyRuntime(runtime, staged);
            File.Copy(exe, Path.Combine(staged, "bin", "larp.exe"));
            File.WriteAllLines(Path.Combine(staged, "BUILD.txt"), [$"LARP PR #{number} at {revision}", $"Runtime: {runtime}"]);
            Directory.Move(staged, installed);
        }

        foreach (string console in new[] { "s", "x" })
        {
            var launcher = Path.Combine(launcherFolder, $"series-{console}-{label}.cmd");
            File.WriteAllText(launcher,
                $"@echo off\r\ncall \"%~dp0pr-builds\\{label}\\series-{console}.cmd\" %*\r\nexit /b %errorlevel%\r\n");
        }
        return Path.Combine(launcherFolder, $"series-s-{label}.cmd");
    }

    private static void CopyRuntime(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in new[] { "series-s.cmd", "series-x.cmd", "game-dir.txt", "options.ini",
                     "bindings.ini", "controls.ini", "LICENSE.txt" })
        {
            var path = Path.Combine(source, file);
            if (File.Exists(path))
                File.Copy(path, Path.Combine(destination, file));
        }
        CopyBin(Path.Combine(source, "bin"), Path.Combine(destination, "bin"));
    }

    private static void CopyBin(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.EnumerateFiles(source))
        {
            if (!Path.GetFileName(file).Equals("larp.exe", StringComparison.OrdinalIgnoreCase))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }
        foreach (string directory in Directory.EnumerateDirectories(source))
            CopyBin(directory, Path.Combine(destination, Path.GetFileName(directory)));
    }

    private static string Run(string folder, StreamWriter log, string command, params string[] args)
    {
        log.WriteLine($"> {command} {string.Join(" ", args)}");
        var start = new ProcessStartInfo(command)
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        // The PR pins its own Rust toolchain. Use rustup's Cargo proxy to honor that pin.
        foreach (string arg in args)
            start.ArgumentList.Add(arg);
        using var process = new Process { StartInfo = start };
        var output = new StringBuilder();
        void WriteLine(string? line)
        {
            if (line != null)
                lock (log)
                    log.WriteLine(line);
        }
        bool collectOutput = args.Length > 0 && args[0] == "rev-parse";
        process.OutputDataReceived += (_, eventArgs) =>
        {
            if (collectOutput && eventArgs.Data != null)
                output.AppendLine(eventArgs.Data);
            WriteLine(eventArgs.Data);
        };
        process.ErrorDataReceived += (_, eventArgs) => WriteLine(eventArgs.Data);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"{Path.GetFileName(command)} {args[0]} exited with code {process.ExitCode}.");
        return output.ToString();
    }
}
