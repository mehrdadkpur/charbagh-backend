namespace Charbagh.Domain.Entities.Identity;

public sealed class UserNotification : BaseEntity
{
    public Guid UserId { get; private set; }
    public string Type { get; private set; } = null!;
    public string Title { get; private set; } = null!;
    public string Message { get; private set; } = null!;
    public string? TargetUrl { get; private set; }
    public bool IsRead { get; private set; }
    public DateTime? ReadAtUtc { get; private set; }

    private UserNotification() { }

    public static UserNotification Create(Guid userId, string type, string title, string message, string? targetUrl = null)
    {
        if (userId == Guid.Empty) throw new ArgumentException("Recipient is required.", nameof(userId));
        if (string.IsNullOrWhiteSpace(type) || type.Trim().Length > 60) throw new ArgumentException("Notification type is invalid.", nameof(type));
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 160) throw new ArgumentException("Notification title is required.", nameof(title));
        if (string.IsNullOrWhiteSpace(message) || message.Trim().Length > 1000) throw new ArgumentException("Notification message is required.", nameof(message));
        if (targetUrl?.Length > 500) throw new ArgumentException("Notification target is too long.", nameof(targetUrl));
        var item = new UserNotification
        {
            Id = Guid.NewGuid(), UserId = userId, Type = type.Trim(), Title = title.Trim(),
            Message = message.Trim(), TargetUrl = string.IsNullOrWhiteSpace(targetUrl) ? null : targetUrl.Trim()
        };
        item.MarkAsCreated();
        return item;
    }

    public void MarkRead()
    {
        if (IsRead) return;
        IsRead = true;
        ReadAtUtc = DateTime.UtcNow;
        MarkAsUpdated();
    }
}
