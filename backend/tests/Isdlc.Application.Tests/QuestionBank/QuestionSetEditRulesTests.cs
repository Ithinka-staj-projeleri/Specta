using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.QuestionBank;
using Isdlc.Application.QuestionBank.Dtos;

namespace Isdlc.Application.Tests.QuestionBank;

/// <summary>The pure rules of editing a question set (docs/question-bank-api.md → B6-2 – B6-4, B6-8).</summary>
public class QuestionSetEditRulesTests
{
    // ---- Questions ----

    [Fact]
    public void CustomKey_IsSetCustomAndNumber() =>
        Assert.Equal("risk-analysis/custom/007", QuestionSetEditRules.CustomKey("risk-analysis", 7));

    [Theory]
    [InlineData("risk-analysis", true)]
    [InlineData("request-analysis", false)]
    public void HasTopic_OnlyRiskAnalysis(string set, bool hasTopic) =>
        Assert.Equal(hasTopic, QuestionSetEditRules.HasTopic(set));

    // ---- Bands ----

    [Theory]
    [InlineData(new[] { 1, 20, 21, 40 }, true)]
    [InlineData(new[] { 5, 5 }, true)]
    [InlineData(new[] { 1, 20, 22, 40 }, false)] // gap
    [InlineData(new[] { 1, 20, 20, 40 }, false)] // overlap
    [InlineData(new[] { 10, 1 }, false)]         // goes down
    [InlineData(new int[0], false)]
    public void AreContiguous_NoGapNoOverlap(int[] bounds, bool contiguous)
    {
        var ranges = bounds.Chunk(2).Select(p => (p[0], p[1])).ToList();

        Assert.Equal(contiguous, QuestionSetEditRules.AreContiguous(ranges));
    }

    private static readonly IReadOnlyList<BandEditDto> RiskBands =
    [
        new(null, "Risk derecesi", [new(1, 2, "Hafif", "C"), new(3, 9, "Yüksek", "A")]),
    ];

    private static BandInputDto Band(string? section, params int[] bounds) => new()
    {
        Section = section,
        Ranges = bounds.Chunk(2).Select(p => new BandRangeInputDto { Min = p[0], Max = p[1] }).ToList(),
    };

    [Fact]
    public void ApplyRanges_ChangesOnlyMinAndMax()
    {
        var bands = QuestionSetEditRules.ApplyRanges(RiskBands, [Band(null, 1, 4, 5, 9)]);

        Assert.Equal([new(1, 4, "Hafif", "C"), new(5, 9, "Yüksek", "A")], bands[0].Ranges);
        Assert.Equal("Risk derecesi", bands[0].Title);
    }

    [Fact]
    public void ApplyRanges_Gap_IsAFieldError()
    {
        var error = Assert.Throws<FieldValidationException>(() => QuestionSetEditRules.ApplyRanges(RiskBands, [Band(null, 1, 4, 6, 9)]));

        Assert.Equal([QuestionSetEditRules.BandsMessage], error.Errors["bands"]);
    }

    [Fact]
    public void ApplyRanges_OtherSectionOrRangeCount_IsAFieldError()
    {
        Assert.Throws<FieldValidationException>(() => QuestionSetEditRules.ApplyRanges(RiskBands, [Band("1", 1, 4, 5, 9)]));
        Assert.Throws<FieldValidationException>(() => QuestionSetEditRules.ApplyRanges(RiskBands, [Band(null, 1, 9)]));
        Assert.Throws<FieldValidationException>(() => QuestionSetEditRules.ApplyRanges(RiskBands, []));
    }

    // ---- Order ----

    [Fact]
    public void IsCompleteOrder_EveryQuestionOnce()
    {
        int[] questions = [1, 2, 3];

        Assert.True(QuestionSetEditRules.IsCompleteOrder(questions, [3, 1, 2]));
        Assert.False(QuestionSetEditRules.IsCompleteOrder(questions, [3, 1]));        // missing
        Assert.False(QuestionSetEditRules.IsCompleteOrder(questions, [3, 1, 1]));     // twice
        Assert.False(QuestionSetEditRules.IsCompleteOrder(questions, [3, 1, 2, 4]));  // not in the set
    }
}
