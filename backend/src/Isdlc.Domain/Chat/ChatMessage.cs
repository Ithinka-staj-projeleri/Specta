using Isdlc.Domain.Common;
using Isdlc.Domain.Identity;

namespace Isdlc.Domain.Chat;

/// <summary>One message in a conversation. Never edited or deleted; not audited. Contract: docs/chat.md.</summary>
public class ChatMessage : ITenantOwned
{
    /// <summary>What a person may write.</summary>
    public const int MaxTextLength = 4000;

    /// <summary>The column: an assistant's answer with its sources may be longer than a person's message.</summary>
    public const int MaxStoredTextLength = 8000;

    public long Id { get; set; }

    public int TenantId { get; set; }

    public long ConversationId { get; set; }
    public Conversation Conversation { get; set; } = null!;

    public ChatAuthorKind AuthorKind { get; set; }

    /// <summary>Who wrote it; null for the assistant.</summary>
    public int? SenderId { get; set; }
    public User? Sender { get; set; }

    public string Text { get; set; } = string.Empty;

    /// <summary>UTC.</summary>
    public DateTime CreatedAt { get; set; }
}

public enum ChatAuthorKind
{
    User,
    Assistant,
}
