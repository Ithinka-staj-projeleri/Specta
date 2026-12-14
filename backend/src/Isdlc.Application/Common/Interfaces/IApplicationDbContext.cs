using Isdlc.Domain.Agents;
using Isdlc.Domain.Automations;
using Isdlc.Domain.Audit;
using Isdlc.Domain.Chat;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Integrations;
using Isdlc.Domain.KnowledgeBase;
using Isdlc.Domain.Meetings;
using Isdlc.Domain.Notifications;
using Isdlc.Domain.OpenIssues;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Requirements;
using Isdlc.Domain.Risks;
using Isdlc.Domain.Tenants;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Isdlc.Application.Common.Interfaces;

/// <summary>
/// Database access for Application services. Implemented by IsdlcDbContext in Infrastructure,
/// so services can query with LINQ without depending on the Infrastructure project.
/// When a module adds an entity, its DbSet is added here and in IsdlcDbContext.
/// </summary>
public interface IApplicationDbContext
{
    DbSet<Tenant> Tenants { get; }
    DbSet<User> Users { get; }
    DbSet<UserPermission> UserPermissions { get; }
    DbSet<Project> Projects { get; }
    DbSet<ProjectAssignee> ProjectAssignees { get; }
    DbSet<RequestDecision> RequestDecisions { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<OpenIssue> OpenIssues { get; }
    DbSet<Meeting> Meetings { get; }
    DbSet<Requirement> Requirements { get; }
    DbSet<RequirementType> RequirementTypes { get; }
    DbSet<RiskCategory> RiskCategories { get; }
    DbSet<Risk> Risks { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<CustomField> CustomFields { get; }
    DbSet<AiUsage> AiUsages { get; }
    DbSet<AutomationSetting> AutomationSettings { get; }
    DbSet<AutomationRun> AutomationRuns { get; }
    DbSet<Milestone> Milestones { get; }
    DbSet<WorkItem> WorkItems { get; }
    DbSet<WorkItemAssignee> WorkItemAssignees { get; }
    DbSet<WorkItemLabel> WorkItemLabels { get; }
    DbSet<WorkItemDependency> WorkItemDependencies { get; }
    DbSet<Label> Labels { get; }
    DbSet<Attachment> Attachments { get; }
    DbSet<ProjectTemplate> ProjectTemplates { get; }
    DbSet<KnowledgeDocument> KnowledgeDocuments { get; }
    DbSet<Conversation> Conversations { get; }
    DbSet<ConversationMember> ConversationMembers { get; }
    DbSet<ChatMessage> ChatMessages { get; }
    DbSet<AzureDevOpsConnection> AzureDevOpsConnections { get; }
    DbSet<AzureDevOpsProjectLink> AzureDevOpsProjectLinks { get; }
    DbSet<AzureDevOpsWorkItemLink> AzureDevOpsWorkItemLinks { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// For the few writes that must succeed or fail together across several saves (opening a company: the company,
    /// its template copy and its first administrator). Services otherwise save once and need no transaction.
    /// </summary>
    Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade Database { get; }

    /// <summary>Change tracking details of a loaded entity (e.g. to mark a property as modified).</summary>
    EntityEntry<TEntity> Entry<TEntity>(TEntity entity) where TEntity : class;
}
