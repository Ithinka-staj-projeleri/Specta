using Isdlc.Domain.Common;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Projects;

namespace Isdlc.Domain.Chat;

/// <summary>
/// A conversation in Mesajlar: two people, a project's team or one person and the AI assistant. Not project data: not
/// audited, never deleted. Contract: docs/chat.md.
/// </summary>
public class Conversation : ITenantOwned
{
    public const int MaxTitleLength = 200;

    public const int MaxDirectKeyLength = 30;

    public long Id { get; set; }

    public int TenantId { get; set; }

    public ConversationKind Kind { get; set; }

    /// <summary>The project of a project group (one per project), or the project an assistant conversation is about.</summary>
    public int? ProjectId { get; set; }
    public Project? Project { get; set; }

    /// <summary>"smallerId:largerId" for a direct conversation, so two people have only one; null otherwise.</summary>
    public string? DirectKey { get; set; }

    /// <summary>An assistant conversation's title, from its first message; null for the others (their title is computed).</summary>
    public string? Title { get; set; }

    public int CreatedById { get; set; }
    public User CreatedBy { get; set; } = null!;

    /// <summary>UTC.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>UTC; null until the first message. The list is sorted by it.</summary>
    public DateTime? LastMessageAt { get; set; }

    public List<ConversationMember> Members { get; set; } = [];
}

public enum ConversationKind
{
    /// <summary>Two people.</summary>
    Direct,

    /// <summary>The project's team: everyone who works on the project (computed, not stored).</summary>
    Project,

    /// <summary>One person and the AI assistant.</summary>
    Assistant,
}
