// SPDX-License-Identifier: GPL-2.0-only
using System.Text.RegularExpressions;

namespace AmericasLauncher.Models;

internal sealed record LarpCityShaderHeap(string? Profile, int? SizeMiB)
{
    private const string LarpProfile = "Larp (shader heap)";

    public string ApplyScope => Profile switch
    {
        null => $"Apply assigns larp.exe to “{LarpProfile}” and changes the heap for every application using that profile.",
        LarpProfile => $"NVIDIA profile “{LarpProfile}”. Changes apply to every application using this profile.",
        _ => $"Apply updates both “{Profile}” and “{LarpProfile}”. Changes apply to every application using either profile."
    };

    public static LarpCityShaderHeap? Parse(string report)
    {
        var match = Regex.Match(report, """^larp\.exe: (?:profile "(?<name>.+)"|in no profile), shader heap (?:(?<mb>[0-9]+) MiB \(0x[0-9a-fA-F]+\)|not set \(the driver's 512 MiB\))$""");
        if (!match.Success) return null;
        var name = match.Groups["name"].Success ? match.Groups["name"].Value : null;
        if (!match.Groups["mb"].Success) return new(name, null);
        return int.TryParse(match.Groups["mb"].Value, out var size) ? new(name, size) : null;
    }
}
