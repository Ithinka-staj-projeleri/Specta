using Isdlc.Domain.Integrations;
using Isdlc.Domain.WorkItems;

namespace Isdlc.Application.Integrations;

/// <summary>
/// Pure rules of the synchronization, tested without a database: how Specta's fields become Azure's and what a link's
/// status is. Contract: docs/azure-devops.md → 4, 5.
/// </summary>
public static class AzureDevOpsSyncRules
{
    /// <summary>Azure's fixed state categories.</summary>
    public static class Categories
    {
        public const string Proposed = "Proposed";
        public const string InProgress = "InProgress";
        public const string Resolved = "Resolved";
        public const string Completed = "Completed";
        public const string Removed = "Removed";
    }

    /// <summary>The tag every item opened by Specta carries in Azure.</summary>
    public const string Tag = "Specta";

    public const string NotLinked = "Proje bir Azure DevOps projesine bağlı değil.";
    public const string NoConnection = "Şirketin Azure DevOps bağlantısı kurulmamış.";
    public const string TokenExpired = "Erişim anahtarı geçersiz ya da süresi dolmuş.";
    public const string ActorInactive = "Bağlantıyı kuran kullanıcı pasif; bağlantıyı yeniden kaydedin.";
    public const string ItemNotFound = "Azure'daki iş bulunamadı (silinmiş olabilir).";
    public const string AzureProjectNotFound = "Azure DevOps projesi bulunamadı.";
    public const string WorkItemTypeNotFound = "Seçilen iş türü bu Azure DevOps projesinde yok.";
    public const string NoUsableState = "Seçilen iş türünde Specta'nın durumlarına karşılık gelen bir durum yok.";
    public const string ChangeLinkFirst = "Başka bir Azure DevOps projesine geçmek için önce bağlantıyı kaldırın.";

    public static string Rejected(string? azureMessage) =>
        Truncate(
            string.IsNullOrWhiteSpace(azureMessage)
                ? "Azure DevOps işi kabul etmedi."
                : $"Azure DevOps işi kabul etmedi: {azureMessage}",
            AzureDevOpsWorkItemLink.LastErrorMaxLength);

    /// <summary>
    /// The Azure category a Specta status goes to (4.1). In Review needs "Resolved", canceled needs "Removed"; a type without
    /// them gets In Progress / Completed.
    /// </summary>
    public static string ToCategory(WorkItemStatus status, IReadOnlyCollection<string> categories) => status switch
    {
        WorkItemStatus.Backlog or WorkItemStatus.Todo => Categories.Proposed,
        WorkItemStatus.InProgress => Categories.InProgress,
        WorkItemStatus.InReview => categories.Contains(Categories.Resolved) ? Categories.Resolved : Categories.InProgress,
        WorkItemStatus.Done => Categories.Completed,
        WorkItemStatus.Canceled or WorkItemStatus.Duplicate =>
            categories.Contains(Categories.Removed) ? Categories.Removed : Categories.Completed,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    /// <summary>The first state of the type in the category the status goes to; null when the type has none there.</summary>
    public static string? ToState(WorkItemStatus status, IReadOnlyList<AzureDevOpsState> states)
    {
        var category = ToCategory(status, states.Select(s => s.Category).ToHashSet());
        return states.FirstOrDefault(s => s.Category == category)?.Name;
    }

    /// <summary>Urgent 1, High 2, Medium 3, Low 4; None is not sent.</summary>
    public static int? ToPriority(WorkItemPriority priority) => priority switch
    {
        WorkItemPriority.Urgent => 1,
        WorkItemPriority.High => 2,
        WorkItemPriority.Medium => 3,
        WorkItemPriority.Low => 4,
        _ => null,
    };

    /// <summary>
    /// Specta keeps plain text, Azure HTML: the markup characters are escaped (letters such as "ü" stay as they are) and
    /// line breaks are kept.
    /// </summary>
    public static string? ToHtml(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? null
            : text
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("\"", "&quot;")
                .Replace("'", "&#39;")
                .Replace("\r\n", "\n")
                .Replace("\n", "<br>");

    /// <summary>What a link's status is right now (docs/azure-devops.md → 2).</summary>
    public static AzureDevOpsSyncStatus StatusOf(AzureDevOpsWorkItemLink link, Guid? linkedAzureProjectId) =>
        StatusOf(link.AzureProjectId, link.IsFailed, link.ChangeCount, link.PushedChangeCount, linkedAzureProjectId);

    public static AzureDevOpsSyncStatus StatusOf(
        Guid azureProjectId, bool isFailed, int changeCount, int pushedChangeCount, Guid? linkedAzureProjectId)
    {
        if (linkedAzureProjectId != azureProjectId)
        {
            return AzureDevOpsSyncStatus.Paused;
        }

        if (isFailed)
        {
            return AzureDevOpsSyncStatus.Failed;
        }

        return changeCount > pushedChangeCount ? AzureDevOpsSyncStatus.Pending : AzureDevOpsSyncStatus.Synced;
    }

    public static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
