// SPDX-License-Identifier: GPL-2.0-only
using System.Text.RegularExpressions;

namespace AmericasLauncher.Services;

internal static partial class TerminalText
{
    // CSI includes color, style, and cursor commands. Require an actual control prefix
    // so ordinary bracketed text in runner output is preserved.
    [GeneratedRegex(@"(?:\x1B\[|\x9B)[0-?]*[ -/]*[@-~]")]
    private static partial Regex ControlSequence();

    internal static string StripControlSequences(string text) => ControlSequence().Replace(text, "");
}
