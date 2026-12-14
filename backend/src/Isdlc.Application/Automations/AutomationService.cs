using Isdlc.Application.Agents;
using Isdlc.Application.Automations.Dtos;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Application.Tenants;
using Isdlc.Domain.Automations;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Automations;

public class AutomationService(
    IApplicationDbContext dbContext,
    ICurrentUserService currentUser,
    IAgentClient agents,
    TimeProvider timeProvider) : IAutomationService
{
    private readonly AgentGate _gate = new(dbContext, currentUser);

    public async Task<AutomationListDto> ListAsync(CancellationToken cancellationToken)
    {
        RequireSignedIn();
        var company = await _gate.CompanyAiAsync(cancellationToken);
        var unavailable = !agents.IsConfigured
            ? "Yapay zekâ servisi bu ortamda açık değil; otomasyonlar çalışmaz."
            : !CompanyAiRules.MaySendText(company.Switches)
                ? "Yapay zekâ yardımcıları şirketiniz için kapalı; açık otomasyonlar da çalışmaz. Şirket Ayarları'ndan açılabilir."
                : null;

        var items = new List<AutomationDto>();
        foreach (var definition in AutomationRules.Catalog)
        {
            items.Add(await ToDtoAsync(definition, cancellationToken));
        }

        return new AutomationListDto(unavailable is null, unavailable, currentUser.IsTenantAdmin, items);
    }

    public async Task<AutomationDto> SetEnabledAsync(
        AutomationKind kind, bool isEnabled, CancellationToken cancellationToken)
    {
        var userId = RequireSignedIn();
        if (!currentUser.IsTenantAdmin)
        {
            throw new ForbiddenException(TenantSettingsService.TenantAdminRequired);
        }

        if (!Enum.IsDefined(kind))
        {
            throw new NotFoundException("Otomasyon bulunamadı.");
        }

        var setting = await dbContext.AutomationSettings.SingleOrDefaultAsync(s => s.Kind == kind, cancellationToken);
        if (setting is null)
        {
            setting = new AutomationSetting { Kind = kind };
            dbContext.AutomationSettings.Add(setting);
        }

        setting.IsEnabled = isEnabled;
        setting.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        setting.UpdatedById = userId;
        await dbContext.SaveChangesAsync(cancellationToken);

        return await ToDtoAsync(AutomationRules.Definition(kind), cancellationToken);
    }

    public async Task<PagedResult<AutomationRunDto>> ListRunsAsync(
        AutomationKind? kind, PageRequest pageRequest, CancellationToken cancellationToken)
    {
        RequireSignedIn();
        var query = dbContext.AutomationRuns.AsNoTracking();
        if (kind is { } only)
        {
            query = query.Where(r => r.Kind == only);
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .ApplyPaging(pageRequest)
            .Select(r => new
            {
                r.Id, r.Kind, r.Status, r.Result, r.LastError, r.Resolution, r.ModelName, r.CreatedAt, r.CompletedAt,
                Project = new AutomationRecordDto(r.Project.Id, r.Project.Code, r.Project.Name),
                Meeting = r.Meeting != null ? new AutomationRecordDto(r.Meeting.Id, r.Meeting.Code, r.Meeting.Code) : null,
            })
            .ToListAsync(cancellationToken);

        // The triage names the request it may duplicate by its code.
        var duplicateIds = rows
            .Where(r => r.Kind == AutomationKind.RequestTriage)
            .Select(r => AutomationRules.Read<RequestTriageResult>(r.Result)?.DuplicateOfProjectId)
            .OfType<int>()
            .ToList();
        var codes = await dbContext.Projects.AsNoTracking()
            .Where(p => duplicateIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Code, cancellationToken);

        var items = rows.Select(r => new AutomationRunDto(
                r.Id, r.Kind, r.Status, r.Project, r.Meeting,
                r.Status == AutomationRunStatus.Done ? SummaryOf(r.Kind, r.Result, codes) : null,
                r.LastError, r.Resolution, r.ModelName, r.CreatedAt, r.CompletedAt))
            .ToList();
        return new PagedResult<AutomationRunDto>(items, total);
    }

    // ---- Helpers ----

    private int RequireSignedIn() =>
        currentUser.UserId ?? throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");

    private async Task<AutomationDto> ToDtoAsync(AutomationDefinition definition, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var isEnabled = await dbContext.AutomationSettings.AsNoTracking()
            .AnyAsync(s => s.Kind == definition.Kind && s.IsEnabled, cancellationToken);
        var runs = dbContext.AutomationRuns.AsNoTracking().Where(r => r.Kind == definition.Kind);
        var monthRuns = await runs.CountAsync(r => r.CreatedAt >= monthStart, cancellationToken);
        var lastRunAt = await runs.MaxAsync(r => (DateTime?)r.CreatedAt, cancellationToken);
        var monthTokens = await dbContext.AiUsages.AsNoTracking()
            .Where(u => u.Assistant == definition.Assistant && u.CreatedAt >= monthStart)
            .SumAsync(u => (long)((u.InputTokens ?? 0) + (u.OutputTokens ?? 0)), cancellationToken);

        return new AutomationDto(
            definition.Kind, definition.Name, definition.Description, definition.Trigger, definition.Does,
            definition.Never, isEnabled, monthRuns, monthTokens, lastRunAt);
    }

    private static string? SummaryOf(AutomationKind kind, string? json, IReadOnlyDictionary<int, string> codes) => kind switch
    {
        AutomationKind.RequestTriage => AutomationRules.Read<RequestTriageResult>(json) is { } triage
            ? RequestTriageRules.Summary(
                triage, triage.DuplicateOfProjectId is { } id ? codes.GetValueOrDefault(id) : null)
            : "Talep değerlendirilmeden karara bağlandı",
        AutomationKind.MeetingActions => AutomationRules.Read<MeetingActionsResult>(json) is { } actions
            ? MeetingActionsRules.Summary(actions)
            : null,
        _ => null,
    };
}
