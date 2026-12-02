namespace ReFrog.Server.Features.Volunteer.Persistence;

/// <summary>
/// Persistence operations for the <c>vol</c> schema (VOL.md Components, AssignmentRepository).
/// Handles queries, inserts, and reactivations under the caller's shared SqlUnitOfWork transaction.
/// </summary>
public interface IVolStore
{
    Task<int> CountHeldAsync(Guid shiftId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, int>> CountsHeldByShiftsAsync(
        IEnumerable<Guid> shiftIds, CancellationToken cancellationToken);

    /// <summary>ACTIVE and PENDING counts by shift id; a shift with nothing held is left out.</summary>
    Task<IReadOnlyDictionary<Guid, AssignmentCounts>> CountsByShiftsAsync(
        IEnumerable<Guid> shiftIds, CancellationToken cancellationToken);

    Task<ShiftAssignment?> FindByShiftAndVolunteerAsync(
        Guid shiftId, Guid volunteerId, CancellationToken cancellationToken);

    /// <summary>The shift's held (ACTIVE or PENDING) assignments, earliest first.</summary>
    Task<IReadOnlyList<ShiftAssignment>> ListHeldByShiftAsync(Guid shiftId, CancellationToken cancellationToken);

    /// <summary>Whether the shift has an assignment in any status, including CANCELLED and DENIED.</summary>
    Task<bool> HasAnyAssignmentAsync(Guid shiftId, CancellationToken cancellationToken);

    Task<IReadOnlySet<Guid>> ListHeldShiftIdsForVolunteerAsync(
        Guid volunteerId, CancellationToken cancellationToken);

    /// <summary>The volunteer's held (ACTIVE and PENDING) assignments, including status.</summary>
    Task<IReadOnlyList<ShiftAssignment>> ListHeldAssignmentsForVolunteerAsync(
        Guid volunteerId, CancellationToken cancellationToken);

    Task<IReadOnlySet<Guid>> ListDeniedShiftIdsForVolunteerAsync(
        Guid volunteerId, CancellationToken cancellationToken);

    Task AddAssignmentAsync(ShiftAssignment assignment, CancellationToken cancellationToken);

    Task UpdateAssignmentAsync(ShiftAssignment assignment, CancellationToken cancellationToken);
}
