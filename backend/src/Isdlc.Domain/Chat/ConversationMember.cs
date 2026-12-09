using Isdlc.Domain.Common;
using Isdlc.Domain.Identity;

namespace Isdlc.Domain.Chat;

/// <summary>
/// A person in a conversation and how far they have read. In a direct or assistant conversation the rows are its members;
/// in a project group membership is computed (ProjectPeople.WorksOn) and a row only keeps where the person has read to.
/// </summary>
public class ConversationMember : ITenantOwned
{
    public long Id { get; set; }

    public int TenantId { get; set; }

    public long ConversationId { get; set; }
    public Conversation Conversation { get; set; } = null!;

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary>The last message the person has seen; null when they have read nothing.</summary>
    public long? LastReadMessageId { get; set; }
}
