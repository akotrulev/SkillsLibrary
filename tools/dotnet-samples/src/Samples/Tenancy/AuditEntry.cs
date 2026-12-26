namespace Samples.Tenancy;

public sealed class AuditEntry : ITenantOwned
{
    private AuditEntry() { }

    public required Guid Id { get; init; }
    public required Guid TenantId { get; init; }
    public required string Actor { get; init; }
    public required DateTimeOffset At { get; init; }
    public required string Action { get; init; }
    public required string Subject { get; init; }
    public required string SubjectId { get; init; }
    public required string Changes { get; init; }

    public static AuditEntry Of(
        Caller caller, DateTimeOffset now, string action, string subject, string subjectId, string changes) => new()
    {
        Id = Guid.CreateVersion7(now),
        TenantId = caller.TenantId,
        Actor = caller.Actor,
        At = now,
        Action = action,
        Subject = subject,
        SubjectId = subjectId,
        Changes = changes,
    };
}
