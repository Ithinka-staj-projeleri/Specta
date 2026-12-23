using Isdlc.Application.Agents;
using Isdlc.Application.Automations;
using Isdlc.Application.Chat;
using Isdlc.Application.Dashboard;
using Isdlc.Application.Audit;
using Isdlc.Application.Identity;
using Isdlc.Application.Integrations;
using Isdlc.Application.KnowledgeBase;
using Isdlc.Application.Meetings;
using Isdlc.Application.Notifications;
using Isdlc.Application.OpenIssues;
using Isdlc.Application.Projects;
using Isdlc.Application.Requirements;
using Isdlc.Application.Risks;
using Isdlc.Application.Search;
using Isdlc.Application.Tenants;
using Isdlc.Application.WorkItems;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registers Application services. Each module adds its own service here.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IAccountStatusService, AccountStatusService>();
        services.AddScoped<IUserAdminService, UserAdminService>();
        services.AddScoped<IPasswordLinkService, PasswordLinkService>();
        services.AddScoped<ITenantService, TenantService>();
        services.AddScoped<IOpenIssueService, OpenIssueService>();
        services.AddScoped<IMeetingService, MeetingService>();
        services.AddScoped<IAgentService, AgentService>();
        // Automations (docs/automations.md): each one is a card service and a handler the shared runner calls.
        services.AddScoped<RequestTriageService>();
        services.AddScoped<IRequestTriageService>(sp => sp.GetRequiredService<RequestTriageService>());
        services.AddScoped<IAutomationHandler>(sp => sp.GetRequiredService<RequestTriageService>());
        services.AddScoped<MeetingActionsService>();
        services.AddScoped<IMeetingActionsService>(sp => sp.GetRequiredService<MeetingActionsService>());
        services.AddScoped<IAutomationHandler>(sp => sp.GetRequiredService<MeetingActionsService>());
        services.AddScoped<IAutomationRunner, AutomationRunner>();
        services.AddScoped<IAutomationService, AutomationService>();
        services.AddScoped<IChatService, ChatService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<ITimelineService, TimelineService>();
        services.AddScoped<IProjectService, ProjectService>();
        services.AddScoped<IProjectStatusService, ProjectStatusService>();
        services.AddScoped<IProjectSummaryService, ProjectSummaryService>();
        services.AddScoped<ITeamWorkloadService, TeamWorkloadService>();
        services.AddScoped<IRequirementService, RequirementService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IUserProfileService, UserProfileService>();
        services.AddScoped<IRiskService, RiskService>();
        services.AddScoped<ISearchService, SearchService>();
        services.AddScoped<ITenantSettingsService, TenantSettingsService>();
        services.AddScoped<ICustomFieldService, CustomFieldService>();
        services.AddScoped<IAiUsageService, AiUsageService>();
        services.AddScoped<IWorkItemService, WorkItemService>();
        services.AddScoped<IMilestoneService, MilestoneService>();
        services.AddScoped<ILabelService, LabelService>();
        services.AddScoped<IRequirementTypeService, RequirementTypeService>();
        services.AddScoped<IRiskCategoryService, RiskCategoryService>();
        services.AddScoped<IAttachmentService, AttachmentService>();
        services.AddScoped<IKnowledgeBaseService, KnowledgeBaseService>();
        services.AddScoped<IProjectTemplateService, ProjectTemplateService>();
        services.AddScoped<ITemplateImportService, TemplateImportService>();
        services.AddScoped<IAzureDevOpsConnectionService, AzureDevOpsConnectionService>();
        services.AddScoped<IAzureDevOpsProjectService, AzureDevOpsProjectService>();
        services.AddScoped<IAzureDevOpsSyncService, AzureDevOpsSyncService>();

        // Modules send through INotificationService; the inbox reads and marks the signed-in user's own notifications.
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<INotificationInboxService, NotificationInboxService>();

        return services;
    }
}
