using System.Globalization;
using System.Text;
using Isdlc.Application.Common;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Domain.OpenIssues;
using Isdlc.Domain.Risks;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Chat;

/// <summary>
/// What the assistant is told about a project (docs/chat.md → 2): the project, its milestones, work items, open risks and
/// open issues, as plain Turkish lines. Capped, so a large project still fits one model call.
/// </summary>
public static class ChatContext
{
    public const int MaxWorkItems = 60;

    public const int MaxRecords = 30;

    public const int MaxLength = 30_000;

    public static async Task<string?> ForProjectAsync(
        IApplicationDbContext dbContext, int? projectId, CancellationToken cancellationToken)
    {
        if (projectId is not { } id)
        {
            return null;
        }

        var project = await dbContext.Projects
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new
            {
                p.Code,
                p.Name,
                p.Description,
                p.Status,
                p.DueDate,
                Assignees = p.Assignees.Select(a => a.User.FullName).ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (project is null)
        {
            return null;
        }

        var milestones = await dbContext.Milestones
            .AsNoTracking()
            .Where(m => m.ProjectId == id && m.IsActive)
            .OrderBy(m => m.SortOrder)
            .Select(m => new { m.Name, m.TargetDate })
            .ToListAsync(cancellationToken);

        var workItems = await dbContext.WorkItems
            .AsNoTracking()
            .Where(w => w.ProjectId == id)
            .OrderBy(w => w.Milestone == null ? int.MaxValue : w.Milestone.SortOrder)
            .ThenBy(w => w.SortOrder)
            .Take(MaxWorkItems)
            .Select(w => new
            {
                w.Code,
                w.Title,
                w.Status,
                w.Priority,
                w.DueDate,
                Milestone = w.Milestone == null ? null : w.Milestone.Name,
                Assignees = w.Assignees.Select(a => a.User.FullName).ToList(),
            })
            .ToListAsync(cancellationToken);

        var risks = await dbContext.Risks
            .AsNoTracking()
            .Where(r => r.ProjectId == id && r.Status != RiskStatus.Closed)
            .OrderByDescending(r => r.Probability * r.Impact)
            .Take(MaxRecords)
            .Select(r => new { r.Code, r.Title, r.Probability, r.Impact, r.Mitigation })
            .ToListAsync(cancellationToken);

        var openIssues = await dbContext.OpenIssues
            .AsNoTracking()
            .Where(i => i.ProjectId == id && i.Status != OpenIssueStatus.Closed)
            .OrderBy(i => i.DueDate == null)
            .ThenBy(i => i.DueDate)
            .Take(MaxRecords)
            .Select(i => new
            {
                i.Code,
                i.Type,
                i.Title,
                i.DueDate,
                Owner = i.OwnerUser != null ? i.OwnerUser.FullName : i.OwnerName,
            })
            .ToListAsync(cancellationToken);

        var text = new StringBuilder();
        Line(text, $"Proje: {project.Code} {project.Name}");
        Line(text, $"Durum: {project.Status.ToDisplayName()}");
        if (project.DueDate is { } due)
        {
            Line(text, $"Bitiş tarihi: {Date(due)}");
        }

        if (project.Assignees.Count > 0)
        {
            Line(text, $"Atananlar: {string.Join(", ", project.Assignees)}");
        }

        if (!string.IsNullOrWhiteSpace(project.Description))
        {
            Line(text, $"Açıklama: {project.Description.Trim()}");
        }

        if (milestones.Count > 0)
        {
            text.AppendLine().AppendLine("Aşamalar:");
            foreach (var m in milestones)
            {
                Line(text, $"- {m.Name}{(m.TargetDate is { } target ? $" (hedef {Date(target)})" : string.Empty)}");
            }
        }

        text.AppendLine().AppendLine(workItems.Count > 0 ? "Görevler:" : "Görev yok.");
        foreach (var w in workItems)
        {
            var parts = new List<string> { StatusName(w.Status) };
            if (w.Priority != WorkItemPriority.None)
            {
                parts.Add($"öncelik {PriorityName(w.Priority)}");
            }

            if (w.Assignees.Count > 0)
            {
                parts.Add($"sorumlu {string.Join(", ", w.Assignees)}");
            }

            if (w.DueDate is { } workItemDue)
            {
                parts.Add($"termin {Date(workItemDue)}");
            }

            if (w.Milestone is not null)
            {
                parts.Add($"aşama {w.Milestone}");
            }

            Line(text, $"- {w.Code} {w.Title} ({string.Join("; ", parts)})");
        }

        if (risks.Count > 0)
        {
            text.AppendLine().AppendLine("Açık riskler:");
            foreach (var r in risks)
            {
                var mitigation = string.IsNullOrWhiteSpace(r.Mitigation) ? string.Empty : $"; önleyici aksiyon: {r.Mitigation.Trim()}";
                Line(text, $"- {r.Code} {r.Title} (skor {r.Probability * r.Impact}{mitigation})");
            }
        }

        if (openIssues.Count > 0)
        {
            text.AppendLine().AppendLine("Açık konular:");
            foreach (var i in openIssues)
            {
                var owner = string.IsNullOrWhiteSpace(i.Owner) ? string.Empty : $"; sorumlu {i.Owner}";
                var issueDue = i.DueDate is { } d ? $"; termin {Date(d)}" : string.Empty;
                Line(text, $"- {i.Code} {i.Title} ({TypeName(i.Type)}{owner}{issueDue})");
            }
        }

        var result = text.ToString().TrimEnd();
        return result.Length > MaxLength ? result[..MaxLength] : result;
    }

    private static void Line(StringBuilder text, string line) => text.Append(line).Append('\n');

    private static string Date(DateOnly date) => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    private static string StatusName(WorkItemStatus status) => status switch
    {
        WorkItemStatus.Backlog => "Bekleyen",
        WorkItemStatus.Todo => "Yapılacak",
        WorkItemStatus.InProgress => "Devam Ediyor",
        WorkItemStatus.InReview => "İncelemede",
        WorkItemStatus.Done => "Tamamlandı",
        WorkItemStatus.Canceled => "İptal Edildi",
        WorkItemStatus.Duplicate => "Mükerrer",
        _ => status.ToString(),
    };

    private static string PriorityName(WorkItemPriority priority) => priority switch
    {
        WorkItemPriority.Urgent => "acil",
        WorkItemPriority.High => "yüksek",
        WorkItemPriority.Medium => "orta",
        WorkItemPriority.Low => "düşük",
        _ => priority.ToString(),
    };

    private static string TypeName(OpenIssueType type) => type switch
    {
        OpenIssueType.Question => "soru",
        OpenIssueType.Action => "aksiyon",
        OpenIssueType.Decision => "karar",
        OpenIssueType.ChangeRequest => "değişiklik talebi",
        OpenIssueType.Dependency => "bağımlılık",
        OpenIssueType.Assumption => "varsayım",
        _ => type.ToString(),
    };
}
