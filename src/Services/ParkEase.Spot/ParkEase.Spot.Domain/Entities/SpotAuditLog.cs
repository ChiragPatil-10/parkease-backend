namespace ParkEase.Spot.Domain.Entities;

public sealed class SpotAuditLog
{
    public Guid    LogId           { get; private set; }
    public Guid    ActorId         { get; private set; }
    public string  Action          { get; private set; } = string.Empty;
    public string  TargetType      { get; private set; } = string.Empty;
    public Guid    TargetId        { get; private set; }
    public string? BeforeStateJson { get; private set; }
    public string? AfterStateJson  { get; private set; }
    public string? IpAddress       { get; private set; }
    public DateTime CreatedAt      { get; private set; }

    private SpotAuditLog() { }

    public static SpotAuditLog Create(
        Guid    actorId,
        string  action,
        Guid    targetId,
        string? beforeStateJson,
        string? afterStateJson,
        string? ipAddress)
    {
        return new SpotAuditLog
        {
            LogId           = Guid.NewGuid(),
            ActorId         = actorId,
            Action          = action,
            TargetType      = "ParkingSpot",
            TargetId        = targetId,
            BeforeStateJson = beforeStateJson,
            AfterStateJson  = afterStateJson,
            IpAddress       = ipAddress,
            CreatedAt       = DateTime.UtcNow
        };
    }
}
