using System.ComponentModel.DataAnnotations;
using Isdlc.Domain.Projects;
using Isdlc.Domain.QuestionBank;

namespace Isdlc.Application.QuestionBank.Dtos;

// Contract: docs/question-bank-api.md → Faz 8 · B6: Soru seti düzenleme

/// <summary>
/// The editing view of a set (GET /question-sets/{setCode}/edit): every question, inactive ones too, and how many answers
/// each question and option has. Every write returns it, so the screen refreshes with one request.
/// </summary>
public record QuestionSetEditDto(
    QuestionSetDto Set,
    bool IsCustomized,
    IReadOnlyList<SharedOptionEditDto> SharedOptions,
    IReadOnlyList<BandEditDto> Bands,
    IReadOnlyList<QuestionEditDto> Questions);

/// <summary>A shared option: only Label and RequiresNote change; the meaning and scoring are fixed (B6-3).</summary>
public record SharedOptionEditDto(
    int Id, string Code, string Label, OptionMeaning? Meaning, bool IsScored, bool RequiresNote, int AnswerCount);

/// <summary>The thresholds of one section; only the ranges' Min and Max change (B6-4).</summary>
public record BandEditDto(string? Section, string Title, IReadOnlyList<BandRangeEditDto> Ranges);

public record BandRangeEditDto(int Min, int Max, string Result, string? Priority);

public record QuestionEditDto(
    int Id,
    string Code,
    int No,
    int Order,
    RequestSource? Subcategory,
    string? Section,
    string? Group,
    string? Topic,
    string Text,
    QuestionRequirement? Requirement,
    string? ExpectedInfo,
    string? RiskDescription,
    string? SuggestedAction,
    string? Reference,
    bool IsActive,
    int AnswerCount);

/// <summary>PUT /question-sets/{setCode}: shared option labels and bands. A list left out is not changed.</summary>
public record UpdateQuestionSetDto
{
    /// <summary>Only the options listed change; each is one of the set's shared options.</summary>
    public List<SharedOptionInputDto>? SharedOptions { get; init; }

    /// <summary>Every band of the set, in the set's order, each with all its ranges in order.</summary>
    public List<BandInputDto>? Bands { get; init; }
}

public record SharedOptionInputDto
{
    [Required]
    public int? Id { get; init; }

    [Required(ErrorMessage = "Seçenek adı zorunludur.")]
    [MaxLength(300)]
    public string Label { get; init; } = string.Empty;

    public bool RequiresNote { get; init; }
}

public record BandInputDto
{
    public string? Section { get; init; }

    [Required]
    public List<BandRangeInputDto> Ranges { get; init; } = [];
}

public record BandRangeInputDto
{
    [Required]
    public int? Min { get; init; }

    [Required]
    public int? Max { get; init; }
}

/// <summary>POST /question-sets/{setCode}/questions and PUT …/questions/{questionId} (B6-2).</summary>
public record SaveQuestionDto
{
    /// <summary>Empty: every subcategory.</summary>
    public RequestSource? Subcategory { get; init; }

    [MaxLength(50)]
    public string? Section { get; init; }

    [MaxLength(200)]
    public string? Group { get; init; }

    /// <summary>Risk analysis only; ignored in the other sets.</summary>
    [MaxLength(200)]
    public string? Topic { get; init; }

    [Required(ErrorMessage = "Soru metni zorunludur.")]
    [MaxLength(1000)]
    public string Text { get; init; } = string.Empty;

    public QuestionRequirement? Requirement { get; init; }

    [MaxLength(2000)]
    public string? ExpectedInfo { get; init; }

    [MaxLength(2000)]
    public string? RiskDescription { get; init; }

    [MaxLength(2000)]
    public string? SuggestedAction { get; init; }

    [MaxLength(1000)]
    public string? Reference { get; init; }

    public bool IsActive { get; init; } = true;
}

/// <summary>PUT /question-sets/{setCode}/order: every question of the set, in the new order.</summary>
public record ReorderQuestionsDto
{
    [Required]
    public List<int> QuestionIds { get; init; } = [];
}
