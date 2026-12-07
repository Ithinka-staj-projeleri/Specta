using System.Text.Json;
using System.Text.Json.Serialization;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Projects;
using Isdlc.Domain.WorkItems;

namespace Isdlc.Infrastructure.Persistence.Seeding;

/// <summary>
/// Shapes of the JSON files in Isdlc.Infrastructure/Seed. They are embedded in the assembly.
/// </summary>
internal static class SeedFiles
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static T Read<T>(string fileName)
    {
        var resourceName = $"Isdlc.Infrastructure.Seed.{fileName}";
        using var stream = typeof(SeedFiles).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Seed file '{fileName}' is not embedded.");

        return JsonSerializer.Deserialize<T>(stream, JsonOptions)
            ?? throw new InvalidOperationException($"Seed file '{fileName}' is empty.");
    }

    public record UsersFile(List<UserSeed> Users);

    /// <summary>
    /// Permissions: the user's permissions (Faz 7 · A2; Faz 8 meanings). IsTenantAdmin: Ithinka's company administrator
    /// (Faz 6 · T4); optional in the file.
    /// </summary>
    public record UserSeed(string FullName, string Email, List<Permission> Permissions, bool IsTenantAdmin = false);

    /// <summary>Labels: the company labels the sample work items use (Faz 8 · B7); added when missing.</summary>
    public record SampleProjectsFile(List<ProjectSeed> Projects, List<LabelSeed>? Labels = null);

    public record LabelSeed(string Name, string Color);

    /// <summary>A sample record in its status. With ParentCode it is an add-on of that project (listed before it).</summary>
    public record ProjectSeed(
        string Code,
        string? ParentCode,
        string Name,
        string Description,
        RequestSource Source,
        RequestChannel RequestChannel,
        string? RequestChannelOther,
        RequestType RequestType,
        string CustomerName,
        string RequesterName,
        string? RequesterContact,
        string? Notes,
        string? OwnerEmail,
        int? Level,
        ProjectPriority? Priority,
        ProjectStatus Status,
        DateOnly RequestDate,
        DateOnly? DueDate,
        DecisionSeed? Decision,
        List<SampleMilestoneSeed>? Milestones = null,
        List<SampleWorkItemSeed>? WorkItems = null,
        List<SampleLinkSeed>? Links = null);

    /// <summary>A sample project's milestone (Faz 8 · B7). Keys are valid only inside the project, like a template's.</summary>
    public record SampleMilestoneSeed(string Key, string Name, string? Description = null, DateOnly? TargetDate = null);

    /// <summary>
    /// A sample work item: a template item (milestone, priority, approval flag, labels by name) plus what belongs to a
    /// project: the status, the assignees' e-mails and the due date. Numbered GRV-001 onwards in the file's order.
    /// </summary>
    public record SampleWorkItemSeed(
        string Key,
        string? MilestoneKey,
        string Title,
        WorkItemStatus Status = WorkItemStatus.Backlog,
        WorkItemPriority Priority = WorkItemPriority.None,
        bool RequiresApproval = false,
        string? Description = null,
        List<string>? Labels = null,
        List<string>? Assignees = null,
        DateOnly? DueDate = null);

    /// <summary>The item with WorkItemKey waits for the one with WaitsForKey.</summary>
    public record SampleLinkSeed(string WorkItemKey, string WaitsForKey);

    /// <summary>
    /// The Talep Ret / Erteleme Formu of a rejected, lost or postponed sample project.
    /// </summary>
    public record DecisionSeed(
        RequestDecisionKind Decision,
        DateOnly DecisionDate,
        string DecidedBy,
        List<DecisionReason> Reasons,
        string? ReasonOther,
        string Explanation,
        DateOnly? ReevaluationDate);
}
