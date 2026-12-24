using System.Text.RegularExpressions;

namespace ParkEase.Vehicle.Domain;

/// <summary>
/// Indian vehicle number format. Spaces and hyphens are ignored, so "KA 05 PE 3601",
/// "ka-05-pe-3601" and "KA05PE3601" are the same plate; the stored form is always the compact one.
/// </summary>
public static class PlateNumberFormat
{
    public const string InvalidMessage = "Enter a valid vehicle number, for example KA05AB1234.";

    // KA05PE3601, MH12AB1234, DL1CAB1234
    private static readonly Regex Standard =
        new("^[A-Z]{2}[0-9]{1,2}[A-Z]{0,3}[0-9]{4}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // 22BH1234AB (BH series)
    private static readonly Regex BhSeries =
        new("^[0-9]{2}BH[0-9]{4}[A-Z]{1,2}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Removes all whitespace and hyphens, then uppercases (invariant).</summary>
    public static string Normalize(string? plate)
    {
        if (string.IsNullOrEmpty(plate))
            return string.Empty;

        var sb = new System.Text.StringBuilder(plate.Length);
        foreach (var c in plate)
            if (!char.IsWhiteSpace(c) && c != '-')
                sb.Append(c);

        return sb.ToString().ToUpperInvariant();
    }

    /// <summary>True when an already normalized plate matches the standard or BH pattern.</summary>
    public static bool IsValid(string? normalized)
        => !string.IsNullOrEmpty(normalized)
           && (Standard.IsMatch(normalized) || BhSeries.IsMatch(normalized));
}
