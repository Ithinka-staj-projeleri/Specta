using System.Globalization;

namespace Isdlc.Application.Projects;

/// <summary>
/// Codes shown to users (docs/projects-api.md → "Proje No"). Pure rules with no database access.
/// A project's Proje No is a plain sequence number kept as text ("14"); it never restarts.
/// Add-ons (ek geliştirme, "14 / EG-01") were removed with RemoveAddOns; such codes stay on the old records and are
/// left out of the sequence.
/// </summary>
public static class ProjectCodes
{
    public static string Format(int number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>The number after the highest Proje No; 1 when there is none yet.</summary>
    public static int NextNumber(string? highestCode) =>
        int.TryParse(highestCode, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number + 1
            : 1;
}
