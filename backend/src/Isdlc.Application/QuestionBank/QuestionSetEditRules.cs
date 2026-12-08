using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.QuestionBank.Dtos;

namespace Isdlc.Application.QuestionBank;

/// <summary>
/// The rules of editing a question set (docs/question-bank-api.md → B6-2 – B6-4, B6-8). Pure: no database, every case
/// unit tested.
/// </summary>
public static class QuestionSetEditRules
{
    public const string RiskAnalysisSetCode = "risk-analysis";

    public const string BandsMessage = "Aralıklar boşluksuz ve çakışmasız olmalıdır.";
    public const string BandsShapeMessage = "Eşiklerin bölümleri ve aralık sayıları değiştirilemez; yalnızca aralıklar değişir.";
    public const string UnknownSharedOptionMessage = "Seçenek bu sette yok.";
    public const string OrderMessage = "Sıra listesi setin bütün sorularını bir kez içermelidir.";

    /// <summary>The key of a question added on screen: "risk-analysis/custom/007". Seeded keys never change.</summary>
    public static string CustomKey(string setCode, int no) => $"{setCode}/custom/{no:000}";

    /// <summary>Topic belongs to risk analysis only; in the other sets it is not kept.</summary>
    public static bool HasTopic(string setCode) => setCode == RiskAnalysisSetCode;

    /// <summary>Ranges in order, each going up, every one starting right after the previous: no gap, no overlap.</summary>
    public static bool AreContiguous(IReadOnlyList<(int Min, int Max)> ranges)
    {
        for (var i = 0; i < ranges.Count; i++)
        {
            if (ranges[i].Min > ranges[i].Max || (i > 0 && ranges[i].Min != ranges[i - 1].Max + 1))
            {
                return false;
            }
        }

        return ranges.Count > 0;
    }

    /// <summary>
    /// The set's bands with the new ranges; only Min and Max change, results stay. Throws 400 (errors.bands) when the
    /// sections or range counts differ or a section's ranges leave a gap or overlap.
    /// </summary>
    public static IReadOnlyList<BandEditDto> ApplyRanges(IReadOnlyList<BandEditDto> current, IReadOnlyList<BandInputDto> input)
    {
        var sameShape = current.Count == input.Count
            && current.Zip(input).All(p => p.First.Section == p.Second.Section && p.First.Ranges.Count == p.Second.Ranges.Count);
        if (!sameShape)
        {
            throw Field("bands", BandsShapeMessage);
        }

        var bands = new List<BandEditDto>();
        foreach (var (band, given) in current.Zip(input))
        {
            var ranges = given.Ranges.Select(r => (Min: r.Min!.Value, Max: r.Max!.Value)).ToList();
            if (!AreContiguous(ranges))
            {
                throw Field("bands", BandsMessage);
            }

            bands.Add(band with
            {
                Ranges = band.Ranges.Zip(ranges).Select(p => p.First with { Min = p.Second.Min, Max = p.Second.Max }).ToList(),
            });
        }

        return bands;
    }

    /// <summary>The new order holds every question of the set exactly once.</summary>
    public static bool IsCompleteOrder(IReadOnlyCollection<int> questionIds, IReadOnlyList<int> order) =>
        order.Count == questionIds.Count && order.Distinct().Count() == order.Count && order.All(questionIds.Contains);

    /// <summary>Trimmed text, or null when empty.</summary>
    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static FieldValidationException Field(string key, string message) => new(new Dictionary<string, string[]> { [key] = [message] });
}
