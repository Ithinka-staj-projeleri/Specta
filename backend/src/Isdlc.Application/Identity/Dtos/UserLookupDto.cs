using Isdlc.Domain.Identity;

namespace Isdlc.Application.Identity.Dtos;

/// <summary>A person to pick in a form (a project's owner, a work item's assignee, ...), with their permissions.</summary>
public record UserLookupDto(int Id, string FullName, IReadOnlyList<Permission> Permissions);
