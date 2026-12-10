namespace Torqd.Api.Domain;

public static class ConversationKind
{
    public const string Direct = "direct";
    public const string Group = "group";
    /// <summary>The chat on one work order.</summary>
    public const string WorkOrder = "wo";
    /// <summary>An open channel for one product line.</summary>
    public const string Channel = "channel";
}

/// <summary>A direct conversation between two people, or a named group.</summary>
public class Conversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Kind { get; set; } = ConversationKind.Direct;
    /// <summary>Group name; direct conversations show the other person's name instead.</summary>
    public string? Name { get; set; }
    /// <summary>For direct conversations: both user ids in order, so a pair only ever has one conversation.</summary>
    public string? DirectKey { get; set; }
    public Guid? WorkOrderId { get; set; }
    public Guid? ProductLineId { get; set; }
    public Guid? CreatedById { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastMessageAt { get; set; } = DateTime.UtcNow;
}

public class ConversationMember
{
    public Guid ConversationId { get; set; }
    public Guid UserId { get; set; }
    public bool IsOwner { get; set; }
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Messages after this are unread for this person.</summary>
    public DateTime LastReadAt { get; set; } = DateTime.UtcNow;
}

public static class MessageKind
{
    public const string Text = "text";
    /// <summary>"Test Admin added Test Floor User" and the like.</summary>
    public const string System = "system";
}

public class Message
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public string Kind { get; set; } = MessageKind.Text;
    public Guid? SenderId { get; set; }
    public string SenderName { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? EditedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
    /// <summary>Pinned to the top of the conversation, by any member.</summary>
    public DateTime? PinnedAt { get; set; }
    public string? PinnedByName { get; set; }
}

/// <summary>A file sent in a message. The file lives in Files storage under its exact name; a second file with the same name in the conversation becomes a new version.</summary>
public class MessageAttachment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MessageId { get; set; }
    public Guid FileId { get; set; }
    public int Version { get; set; }
    public string Name { get; set; } = "";
    public long Size { get; set; }
}

public class MessageReaction
{
    public Guid MessageId { get; set; }
    public Guid UserId { get; set; }
    public string Emoji { get; set; } = "";
    public string UserName { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
