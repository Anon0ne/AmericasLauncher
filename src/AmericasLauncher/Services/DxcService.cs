// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;

namespace AmericasLauncher.Services;

/// <summary>
/// Finds a DirectX shader compiler (dxc.exe) that accepts "-HV 2021". Vodka compiles its shaders with that flag,
/// and an older dxc (the one in an old Windows SDK, or on PATH) stops with "Unknown HLSL version: 2021".
/// Every installed Windows Kits version is tried, newest first, with a small test shader.
/// </summary>
public static class DxcService
{
    private static readonly string KitsBin = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Windows Kits", "10", "bin");

    /// <summary>The path of a dxc.exe that compiles with -HV 2021, or null when none is installed.</summary>
    public static async Task<string?> FindCompatibleAsync(Action<string> log, CancellationToken ct)
    {
        var candidates = new List<string>();
        try
        {
            if (Directory.Exists(KitsBin))
            {
                candidates.AddRange(Directory.EnumerateDirectories(KitsBin)
                    .Select(v => (Dir: v, Version: Version.TryParse(Path.GetFileName(v), out var ver) ? ver : new Version(0, 0)))
                    .OrderByDescending(v => v.Version)
                    .Select(v => Path.Combine(v.Dir, "x64", "dxc.exe"))
                    .Where(File.Exists));
            }
        }
        catch { /* no kits */ }
        candidates.Add("dxc");

        foreach (var dxc in candidates)
        {
            if (await SupportsHlsl2021Async(dxc, ct))
            {
                log($"[ok] Shader compiler: {dxc}");
                return dxc;
            }
        }
        log("[!!] No installed shader compiler (dxc.exe) accepts HLSL 2021. Vodka needs a newer Windows SDK.");
        return null;
    }

    /// <summary>Compiles a one-line compute shader with "-HV 2021". True when dxc exits with 0.</summary>
    private static async Task<bool> SupportsHlsl2021Async(string dxc, CancellationToken ct)
    {
        var dir = Path.Combine(Path.GetTempPath(), "AmericasLauncher-dxc");
        try
        {
            Directory.CreateDirectory(dir);
            var source = Path.Combine(dir, "probe.hlsl");
            var output = Path.Combine(dir, "probe.dxil");
            await File.WriteAllTextAsync(source, "[numthreads(1,1,1)] void main() { }\n", ct);
            var psi = new ProcessStartInfo(dxc,
                $"-nologo -T cs_6_0 -E main -HV 2021 \"{source}\" -Fo \"{output}\"")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            using var proc = Process.Start(psi);
            if (proc == null) return false;
            var stdout = proc.StandardOutput.ReadToEndAsync(ct);
            var stderr = proc.StandardError.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromSeconds(30), ct);
            await Task.WhenAll(stdout, stderr);
            return proc.ExitCode == 0;
        }
        catch (OperationCanceledException) { throw; }
        catch { return false; }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* temp folder */ }
        }
    }
}
