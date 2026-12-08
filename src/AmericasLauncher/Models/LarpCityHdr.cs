// SPDX-License-Identifier: GPL-2.0-only
namespace AmericasLauncher.Models;

public sealed record LarpCityHdr(bool Enable = false, int? PeakNits = null, int? PaperWhite = null)
{
    // LarpCity's launch.ps1 clears LARP_* before starting the game. hdr.rs also reads these aliases.
    public IReadOnlyDictionary<string, string?> Environment()
    {
        var env = new Dictionary<string, string?>();
        if (Enable) env["DARNER_HDR"] = "1";
        if (PeakNits is >= 200 and <= 10000) env["DARNER_HDR_MAX_NITS"] = PeakNits.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (PaperWhite is >= 80 and <= 500) env["DARNER_HDR_PAPER_WHITE"] = PaperWhite.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return env;
    }
}
