using ReFrog.Contracts.Volunteer;

namespace ReFrog.Server.Features.Volunteer.Persistence;

public sealed class VolunteerAccessRequest
{
    public Guid Id { get; init; }
    public Guid AccountId { get; init; }
    public Guid EventId { get; init; }
    public long Generation { get; init; }
    public string Status { get; set; } = VolunteerRequestStatus.Pending;
    public DateTimeOffset RequestedAt { get; init; }
    public DateTimeOffset StatusChangedAt { get; set; }
}

public sealed class VolunteerAccessAttempt
{
    public Guid AccountId { get; init; }
    public Guid AttemptId { get; init; }
    public Guid EventId { get; init; }
    public int EventYear { get; init; }
    public Guid RequestId { get; init; }
    public long Generation { get; init; }
    public required string Outcome { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
}
