namespace ParkEase.Auth.Domain.Entities;

public class AuditLog
{
    public Guid    LogId       { get; private set; }
    public Guid    ActorId     { get; private set; }
    public string  Action      { get; private set; } = string.Empty;
    public string  TargetType  { get; private set; } = string.Empty;
    public Guid    TargetId    { get; private set; }

    public string? BeforeStateJson { get; private set; }
    public string? AfterStateJson  { get; private set; }

    public string? IpAddress  { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private AuditLog() { }

    public static AuditLog Create(
        Guid    actorId,
        string  action,
        string  targetType,
        Guid    targetId,
        string? beforeStateJson,
        string? afterStateJson,
        string? ipAddress)
    {
        if (actorId == Guid.Empty)
            throw new ArgumentException("ActorId is required");

        if (string.IsNullOrWhiteSpace(action))
            throw new ArgumentException("Action is required");

        if (string.IsNullOrWhiteSpace(targetType))
            throw new ArgumentException("TargetType is required");

        if (targetId == Guid.Empty)
            throw new ArgumentException("TargetId is required");

        return new AuditLog
        {
            LogId           = Guid.NewGuid(),
            ActorId         = actorId,
            Action          = action,
            TargetType      = targetType,
            TargetId        = targetId,
            BeforeStateJson = beforeStateJson,
            AfterStateJson  = afterStateJson,
            IpAddress       = ipAddress,
            CreatedAt       = DateTime.UtcNow
        };
    }
}