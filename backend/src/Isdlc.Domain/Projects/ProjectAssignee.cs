using Isdlc.Domain.Common;
using Isdlc.Domain.Identity;

namespace Isdlc.Domain.Projects;

/// <summary>
/// One of a project's assignees (Atananlar): the people the request is assigned to, any active users of the company.
/// A link row: removed when the person is taken off; the audit log keeps both changes.
/// </summary>
public class ProjectAssignee : AuditableEntity, IAudited, IProjectRecord, ITenantOwned
{
    public int Id { get; set; }

    public int TenantId { get; set; }

    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public int UserId { get; set; }
    public User User { get; set; } = null!;
}
