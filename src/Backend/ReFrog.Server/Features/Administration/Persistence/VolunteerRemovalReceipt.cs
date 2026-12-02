namespace ReFrog.Server.Features.Administration.Persistence;

internal sealed class VolunteerRemovalReceipt
{
    public Guid ActorId { get; init; }
    public Guid AttemptId { get; init; }
    public Guid EventId { get; init; }
    public Guid TargetId { get; init; }
    public required string TargetKind { get; init; }
    public required string Choice { get; init; }
    public required string Outcome { get; init; }
    public required string ConfirmationHash { get; init; }
    public required string BeforeState { get; init; }
    public required string AfterState { get; init; }
    public bool? Restricted { get; init; }
}
