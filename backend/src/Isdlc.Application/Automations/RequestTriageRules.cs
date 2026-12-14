using Isdlc.Domain.Automations;
using Isdlc.Domain.Projects;

namespace Isdlc.Application.Automations;

public enum RequestTriageOutcome
{
    /// <summary>Who wants what, and why, is clear; at most the type is corrected.</summary>
    Ready,

    /// <summary>One thing is missing without which nobody can decide; the message is the question.</summary>
    MissingInfo,

    /// <summary>Another request asks the same; nothing is closed or merged.</summary>
    Duplicate,
}

/// <summary>What the triage stores in AutomationRun.Result.</summary>
public record RequestTriageResult(
    RequestTriageOutcome Outcome, string? Message, RequestType? SuggestedType, int? DuplicateOfProjectId);

/// <summary>Rules of the request triage (docs/automations.md → 4.1); pure, tested without a database.</summary>
public static class RequestTriageRules
{
    public const int MaxMessageLength = 600;

    /// <summary>The company's other requests sent to the agent, newest first.</summary>
    public const int MaxOthers = 100;

    /// <summary>How much of each other request's description the agent reads.</summary>
    public const int OtherDescriptionLength = 300;

    public const string NothingToApplyMessage = "Uygulanacak bir öneri yok.";

    public static RequestTriageOutcome? OutcomeOf(string? value) => value switch
    {
        "ready" => RequestTriageOutcome.Ready,
        "missing_info" => RequestTriageOutcome.MissingInfo,
        "duplicate" => RequestTriageOutcome.Duplicate,
        _ => null,
    };

    /// <summary>A type the request does not have yet; "Emin değilim" is never suggested.</summary>
    public static RequestType? SuggestedType(string? value, RequestType current) =>
        Enum.TryParse<RequestType>(value, out var type)
        && Enum.IsDefined(type)
        && type != RequestType.Unsure
        && type != current
        && value == type.ToString()
            ? type
            : null;

    /// <summary>Something to say: a question, a duplicate or a type.</summary>
    public static bool SaysSomething(RequestTriageResult result) =>
        result.Outcome is RequestTriageOutcome.MissingInfo or RequestTriageOutcome.Duplicate
        || result.SuggestedType is not null;

    /// <summary>The card is shown while nobody closed it and there is something to show.</summary>
    public static bool IsShown(AutomationRun run, RequestTriageResult? result) =>
        run.Resolution is null
        && (run.Status != AutomationRunStatus.Done || (result is not null && SaysSomething(result)));

    public static string TypeName(RequestType type) => type switch
    {
        RequestType.Bug => "Hata",
        RequestType.Discussion => "Tartışma",
        RequestType.Feature => "Özellik",
        _ => "Emin değilim",
    };

    /// <summary>A line for the runs list.</summary>
    public static string Summary(RequestTriageResult result, string? duplicateOfCode) => result.Outcome switch
    {
        RequestTriageOutcome.MissingInfo => $"Bir bilgi eksik: {result.Message}",
        RequestTriageOutcome.Duplicate => $"{duplicateOfCode} numaralı taleple aynı olabilir",
        _ when result.SuggestedType is { } type => $"Karara hazır; tür {TypeName(type)} olmalı",
        _ => "Karara hazır",
    };

    /// <summary>The notification the requester and the assignees get; null when nothing needs saying.</summary>
    public static string? NotificationFor(
        RequestTriageResult result, Project project, string? duplicateOfCode, string? duplicateOfName)
    {
        var request = $"{project.Code} · {project.Name}";
        return result.Outcome switch
        {
            RequestTriageOutcome.MissingInfo => $"{request}: Asistan talep için bir bilgi istiyor: {result.Message}",
            RequestTriageOutcome.Duplicate when duplicateOfCode is not null =>
                $"{request}: Asistana göre {duplicateOfCode} · {duplicateOfName} talebiyle aynı işi istiyor olabilir.",
            _ when result.SuggestedType is { } type =>
                $"{request}: Asistan talebin türünün {TypeName(type)} olmasını öneriyor.",
            _ => null,
        };
    }
}
