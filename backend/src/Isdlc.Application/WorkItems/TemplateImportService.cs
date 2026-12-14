using Isdlc.Application.Agents;
using Isdlc.Application.Agents.Dtos;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Tenants;
using Isdlc.Application.WorkItems.Dtos;
using Isdlc.Domain.Agents;
using Microsoft.Extensions.Logging;

namespace Isdlc.Application.WorkItems;

/// <summary>
/// A project template drafted from a page of an .eddx flow diagram, for the template editor; nothing is saved. The
/// steps, their order and links come from the file itself (EddxTemplateRules). When the company allows it, the AI service
/// then only groups them into milestones and marks the approvals; without it the draft comes without milestones.
/// Company administrators only, like saving a template. Contract: docs/work-items.md → "Akış şemasından şablon (.eddx)".
/// </summary>
public class TemplateImportService(
    IApplicationDbContext dbContext,
    ICurrentUserService currentUser,
    IAgentClient agents,
    ILogger<TemplateImportService>? logger = null) : ITemplateImportService
{
    public const string NoFileMessage = "Dosya seçilmelidir.";

    public const string WrongTypeMessage = "Yalnızca Edraw akış şeması (.eddx) yüklenebilir.";

    public const string NoSuchPageMessage = "Dosyada bu sayfa yok.";

    public const string NotGroupedMessage =
        "Yapay zekâ kapalı olduğu için görevler aşamalara ayrılmadı; aşamaları kendiniz ekleyebilirsiniz.";

    private readonly AgentGate _gate = new(dbContext, currentUser, logger);

    public async Task<IReadOnlyList<EddxPageDto>> ListPagesAsync(
        Stream? file, string? fileName, long length, CancellationToken cancellationToken)
    {
        var pages = await ReadAsync(file, fileName, length, cancellationToken);
        return pages
            .Select(p => new EddxPageDto(p.Number, p.Name, StepCount(p)))
            .ToList();
    }

    public async Task<TemplateDraftDto> DraftAsync(
        Stream? file, string? fileName, long length, int pageNumber, CancellationToken cancellationToken)
    {
        var pages = await ReadAsync(file, fileName, length, cancellationToken);
        var page = pages.FirstOrDefault(p => p.Number == pageNumber)
            ?? throw new BusinessRuleException(NoSuchPageMessage);

        var (draft, steps) = EddxTemplateRules.ToDraft(page, fileName!);
        var (grouped, modelName) = await GroupAsync(draft, steps, cancellationToken);

        var (content, warnings) = TemplateDraftRules.Clean(grouped);
        return new TemplateDraftDto(grouped.Name, grouped.Description, content, warnings, modelName);
    }

    /// <summary>
    /// Milestones and approvals from the AI service; the draft as it is, with a note, when the service is off, the
    /// company does not allow it, or the call fails. A failed call never loses the file's flow.
    /// </summary>
    private async Task<(TemplateAgentDraft Draft, string ModelName)> GroupAsync(
        TemplateAgentDraft draft, IReadOnlyList<EddxTemplateRules.Step> steps, CancellationToken cancellationToken)
    {
        if (!agents.IsConfigured || !await agents.IsAvailableAsync(cancellationToken))
        {
            return (WithWarning(draft, NotGroupedMessage), string.Empty);
        }

        TemplateGroupResult result;
        try
        {
            var model = await _gate.EnsureCompanyAllowsAsync(sendsText: true, cancellationToken);
            var request = new TemplateGroupRequest(
                draft.Name ?? string.Empty,
                steps.Select(s => new TemplateGroupItem(s.Key, s.Title, s.IsDecision)).ToList(),
                model);
            result = await _gate.TrackAsync(
                AiAssistant.TemplateDraft, null, model,
                () => agents.GroupTemplateAsync(request, cancellationToken),
                r => r.Usage,
                cancellationToken);
        }
        catch (ServiceUnavailableException error)
        {
            return (WithWarning(draft, $"{error.Message} Görevler aşamalara ayrılmadan alındı."), string.Empty);
        }

        var milestoneKeys = result.Milestones.Select(m => m.Key).ToHashSet();
        var assignments = result.Assignments
            .GroupBy(a => a.WorkItemKey)
            .ToDictionary(g => g.Key, g => g.First());
        var items = draft.WorkItems
            .Select(w => assignments.TryGetValue(w.Key, out var a)
                ? w with
                {
                    MilestoneKey = a.MilestoneKey is not null && milestoneKeys.Contains(a.MilestoneKey) ? a.MilestoneKey : null,
                    RequiresApproval = a.RequiresApproval,
                }
                : w)
            .ToList();

        return (draft with
        {
            Milestones = result.Milestones,
            WorkItems = items,
            Warnings = [.. draft.Warnings, .. result.Warnings],
            ModelName = result.ModelName,
            Usage = result.Usage,
        }, result.ModelName);
    }

    private async Task<IReadOnlyList<EddxFlow.Page>> ReadAsync(
        Stream? file, string? fileName, long length, CancellationToken cancellationToken)
    {
        EnsureTenantAdmin();

        if (file is null || length == 0 || string.IsNullOrWhiteSpace(fileName))
        {
            throw new BusinessRuleException(NoFileMessage);
        }
        if (!string.Equals(Path.GetExtension(fileName), EddxFlow.Extension, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException(WrongTypeMessage);
        }
        if (length > TemplateDraftLimits.MaxFileBytes)
        {
            throw new BusinessRuleException("Dosya en fazla 10 MB olabilir.");
        }

        // A zip needs a stream it can seek in.
        using var copy = new MemoryStream();
        await file.CopyToAsync(copy, cancellationToken);
        copy.Position = 0;
        return EddxFlow.Read(copy);
    }

    /// <summary>Boxes joined by arrows, start and end marks included: enough to tell a flow from a cover page.</summary>
    private static int StepCount(EddxFlow.Page page)
    {
        var ids = page.Boxes.Select(b => b.Id).ToHashSet();
        return page.Arrows
            .Where(a => ids.Contains(a.FromId) && ids.Contains(a.ToId))
            .SelectMany(a => new[] { a.FromId, a.ToId })
            .Distinct()
            .Count();
    }

    private static TemplateAgentDraft WithWarning(TemplateAgentDraft draft, string warning) =>
        draft with { Warnings = [.. draft.Warnings, warning] };

    private void EnsureTenantAdmin()
    {
        if (currentUser.UserId is null || !currentUser.IsTenantAdmin || currentUser.TenantId is null)
        {
            throw new ForbiddenException(TenantSettingsService.TenantAdminRequired);
        }
    }
}
