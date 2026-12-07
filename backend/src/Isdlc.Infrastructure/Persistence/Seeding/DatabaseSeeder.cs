using Isdlc.Application.WorkItems;
using Isdlc.Application.WorkItems.Dtos;
using Isdlc.Domain.Common;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Projects;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using static Isdlc.Infrastructure.Persistence.Seeding.SeedFiles;

namespace Isdlc.Infrastructure.Persistence.Seeding;

/// <summary>
/// Loads Ithinka's development data from the JSON seed files into the company in ITenantContext. Rules: docs/data-model.md,
/// "Seed verisi". Every part can run again, so restarting the API is safe. Faz 8: there are no flow or document type
/// templates any more; a new company starts empty (karar 15).
/// </summary>
public class DatabaseSeeder(IsdlcDbContext db, TimeProvider timeProvider, ILogger<DatabaseSeeder> logger)
{
    /// <summary>
    /// Ithinka's development data: the users of Seed/users.json and, in development, the sample projects.
    /// Each part runs only when the company has none yet. Never for another company (docs/multi-tenancy.md → Seed ve şablon).
    /// </summary>
    public async Task SeedDevelopmentCompanyAsync(bool includeSampleProjects, CancellationToken cancellationToken = default)
    {
        await SeedUsersAsync(cancellationToken);
        if (includeSampleProjects)
        {
            await SeedSampleProjectsAsync(cancellationToken);
        }
    }

    private async Task SeedUsersAsync(CancellationToken cancellationToken)
    {
        var file = Read<UsersFile>("users.json");
        if (await db.Users.AnyAsync(cancellationToken))
        {
            await EnsureTenantAdminAsync(file, cancellationToken);
            return;
        }

        db.Users.AddRange(file.Users.Select(u => new User
        {
            FullName = u.FullName,
            Email = u.Email,
            IsTenantAdmin = u.IsTenantAdmin,
            Permissions = u.Permissions.Select(p => new UserPermission { Permission = p }).ToList(),
        }));
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Seeded {Users} users.", file.Users.Count);
    }

    /// <summary>
    /// A database seeded before Faz 6 has Ithinka's users but no company administrator, so nobody could open the user and
    /// settings pages. Only then the users marked in the file become administrators; an administrator the company chose
    /// is never changed.
    /// </summary>
    private async Task EnsureTenantAdminAsync(UsersFile file, CancellationToken cancellationToken)
    {
        if (await db.Users.AnyAsync(u => u.IsTenantAdmin && u.IsActive, cancellationToken))
        {
            return;
        }

        var emails = file.Users.Where(u => u.IsTenantAdmin).Select(u => u.Email).ToList();
        var admins = await db.Users.Where(u => emails.Contains(u.Email) && u.IsActive).ToListAsync(cancellationToken);
        if (admins.Count == 0)
        {
            return;
        }

        admins.ForEach(u => u.IsTenantAdmin = true);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Made {Users} seed user(s) the company administrator.", admins.Count);
    }

    /// <summary>
    /// The sample requests and projects, each in the status the file gives it. A rejected, lost or postponed one has its
    /// Talep Ret / Erteleme Formu, recorded on the decision date by the first user with the approval permission.
    /// </summary>
    private async Task SeedSampleProjectsAsync(CancellationToken cancellationToken)
    {
        if (await db.Projects.AnyAsync(cancellationToken))
        {
            return;
        }

        var file = Read<SampleProjectsFile>("sample-projects.json");
        var projectsByCode = new Dictionary<string, Project>();
        var users = await db.Users.Include(u => u.Permissions).OrderBy(u => u.Id).ToListAsync(cancellationToken);
        var now = timeProvider.GetUtcNow().UtcDateTime;

        foreach (var seed in file.Projects)
        {
            var parent = seed.ParentCode is null
                ? null
                : projectsByCode.GetValueOrDefault(seed.ParentCode)
                    ?? throw new InvalidOperationException(
                        $"Sample project {seed.Code}: parent {seed.ParentCode} must be listed before it.");

            var owner = FindUser(users, seed.OwnerEmail, seed.Code);
            var createdById = owner?.Id ?? FirstUserWith(users, Permission.Analysis).Id;
            var createdAt = Min(ToUtc(seed.RequestDate), now);

            var project = new Project
            {
                Code = seed.Code,
                Name = seed.Name,
                Description = seed.Description,
                Kind = ProjectKind.Request,
                Source = seed.Source,
                RequestChannel = seed.RequestChannel,
                RequestChannelOther = seed.RequestChannelOther,
                RequestType = seed.RequestType,
                CustomerName = seed.CustomerName,
                RequesterName = seed.RequesterName,
                RequesterContact = seed.RequesterContact,
                Notes = seed.Notes,
                OwnerId = owner?.Id,
                Level = seed.Level,
                Priority = seed.Priority,
                Status = seed.Status,
                ParentProject = parent,
                RequestDate = seed.RequestDate,
                DueDate = seed.DueDate,
                CreatedAt = createdAt,
                CreatedById = createdById,
            };

            if (seed.Decision is { } decision)
            {
                if (seed.Status is not (ProjectStatus.Rejected or ProjectStatus.Lost or ProjectStatus.Postponed))
                {
                    throw new InvalidOperationException(
                        $"Sample project {seed.Code}: only a rejected, lost or postponed project has a decision.");
                }

                var approverId = FirstUserWith(users, Permission.Approval).Id;
                var decidedAt = Min(ToUtc(decision.DecisionDate), now);
                db.RequestDecisions.Add(new RequestDecision
                {
                    Project = project,
                    Decision = decision.Decision,
                    DecisionDate = decision.DecisionDate,
                    DecidedBy = decision.DecidedBy,
                    Reasons = decision.Reasons,
                    ReasonOther = decision.ReasonOther,
                    Explanation = decision.Explanation,
                    ReevaluationDate = decision.ReevaluationDate,
                    CreatedAt = decidedAt,
                    CreatedById = approverId,
                });
                project.UpdatedAt = decidedAt;
                project.UpdatedById = approverId;
            }

            db.Projects.Add(project);
            projectsByCode[seed.Code] = project;
        }

        await db.SaveChangesAsync(cancellationToken);

        // Milestones and work items need the projects' ids, so they come in a second save.
        var labelIds = await SeedSampleLabelsAsync(file.Labels ?? [], users, now, cancellationToken);
        var items = 0;
        foreach (var seed in file.Projects.Where(s => s.WorkItems is { Count: > 0 } || s.Milestones is { Count: > 0 }))
        {
            items += AddSampleWorkItems(seed, projectsByCode[seed.Code], labelIds, users, now);
        }
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Seeded {Projects} sample projects with {Items} work items.", file.Projects.Count, items);
    }

    /// <summary>The labels the sample work items use, by name; the ones the company already has are kept as they are.</summary>
    private async Task<Dictionary<string, int>> SeedSampleLabelsAsync(
        List<LabelSeed> seeds, List<User> users, DateTime now, CancellationToken cancellationToken)
    {
        var existing = await db.Labels.ToListAsync(cancellationToken);
        var adminId = users.FirstOrDefault(u => u.IsTenantAdmin)?.Id ?? users[0].Id;
        foreach (var seed in seeds.Where(s => existing.All(l => l.Name != s.Name)))
        {
            var label = new Label { Name = seed.Name, Color = seed.Color };
            Stamp(label, now, adminId);
            db.Labels.Add(label);
            existing.Add(label);
        }
        await db.SaveChangesAsync(cancellationToken);
        return existing.ToDictionary(l => l.Name, l => l.Id);
    }

    /// <summary>
    /// A sample project's milestones, work items and links, checked with the template rules and with the waiting rule
    /// (an item that has started waits only for finished ones), so the samples show what the screens allow.
    /// Returns how many items were added.
    /// </summary>
    private int AddSampleWorkItems(
        ProjectSeed seed, Project project, Dictionary<string, int> labelIds, List<User> users, DateTime now)
    {
        var milestoneSeeds = seed.Milestones ?? [];
        var itemSeeds = seed.WorkItems ?? [];
        var content = new ProjectTemplateContentDto
        {
            Milestones = milestoneSeeds
                .Select(m => new TemplateMilestoneDto { Key = m.Key, Name = m.Name, Description = m.Description })
                .ToList(),
            WorkItems = itemSeeds
                .Select(w => new TemplateWorkItemDto
                {
                    Key = w.Key,
                    MilestoneKey = w.MilestoneKey,
                    Title = w.Title,
                    Description = w.Description,
                    Priority = w.Priority,
                    RequiresApproval = w.RequiresApproval,
                    LabelIds = (w.Labels ?? [])
                        .Select(name => labelIds.TryGetValue(name, out var id)
                            ? id
                            : throw new InvalidOperationException(
                                $"Sample project {seed.Code}: label '{name}' is not in the file."))
                        .ToList(),
                })
                .ToList(),
            Links = (seed.Links ?? [])
                .Select(l => new TemplateLinkDto { WorkItemKey = l.WorkItemKey, WaitsForKey = l.WaitsForKey })
                .ToList(),
        };

        var errors = ProjectTemplateRules.Validate(content, labelIds.Values.ToHashSet());
        if (errors.Count > 0)
        {
            throw new InvalidOperationException($"Sample project {seed.Code}: "
                + string.Join("; ", errors.Select(e => $"{e.Key} {e.Value[0]}")));
        }

        var built = ProjectTemplateRules.Build(content, project.Id, labelIds.Values.ToHashSet());
        var creatorId = project.CreatedById;
        var start = project.CreatedAt;

        for (var i = 0; i < built.Milestones.Count; i++)
        {
            built.Milestones[i].TargetDate = milestoneSeeds[i].TargetDate;
            Stamp(built.Milestones[i], start, creatorId);
        }

        for (var i = 0; i < built.WorkItems.Count; i++)
        {
            var item = built.WorkItems[i];
            var itemSeed = itemSeeds[i];
            Stamp(item, start, creatorId);
            item.Status = itemSeed.Status;
            item.DueDate = itemSeed.DueDate;
            foreach (var label in item.Labels)
            {
                Stamp(label, start, creatorId);
            }
            foreach (var email in itemSeed.Assignees ?? [])
            {
                var assignee = new WorkItemAssignee { ProjectId = project.Id, UserId = FindUser(users, email, seed.Code)!.Id };
                Stamp(assignee, start, creatorId);
                item.Assignees.Add(assignee);
            }

            // One day per item from the project's start, never in the future: the history reads in order.
            if (item.Status != WorkItemRules.InitialStatus)
            {
                var changedAt = Min(start.AddDays(i + 1), now);
                var times = WorkItemRules.TimestampsAfter(item.Status, new WorkItemTimestamps(null, null), changedAt);
                (item.CompletedAt, item.CanceledAt) = (times.CompletedAt, times.CanceledAt);
                item.UpdatedAt = changedAt;
                item.UpdatedById = item.Assignees.FirstOrDefault()?.UserId ?? creatorId;
            }
        }

        foreach (var link in built.Links)
        {
            if (WorkItemRules.NeedsAwaitedItemsFinished(link.WorkItem.Status) && !WorkItemRules.IsFinished(link.WaitsFor.Status))
            {
                throw new InvalidOperationException(
                    $"Sample project {seed.Code}: '{link.WorkItem.Title}' has started but waits for '{link.WaitsFor.Title}'.");
            }
            Stamp(link, start, creatorId);
        }

        db.Milestones.AddRange(built.Milestones);
        db.WorkItems.AddRange(built.WorkItems);
        db.WorkItemDependencies.AddRange(built.Links);
        return built.WorkItems.Count;
    }

    /// <summary>Seed rows have no signed-in user, so who and when are set here.</summary>
    private static void Stamp(AuditableEntity entity, DateTime at, int userId)
    {
        entity.CreatedAt = at;
        entity.CreatedById = userId;
    }

    private static User? FindUser(List<User> users, string? email, string projectCode) =>
        email is null
            ? null
            : users.SingleOrDefault(u => u.Email == email)
                ?? throw new InvalidOperationException($"Sample project {projectCode}: user '{email}' does not exist.");

    private static User FirstUserWith(List<User> users, Permission permission) =>
        users.FirstOrDefault(u => u.Permissions.Any(p => p.Permission == permission))
            ?? throw new InvalidOperationException($"Seed error: no user with permission {permission}.");

    private static DateTime ToUtc(DateOnly date) => date.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc);

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}
