using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ReFrog.Server.Features.Authentication.Persistence;

public sealed class AuthAccount : IdentityUser<Guid>;

public sealed class VolunteerEventAccess
{
    public Guid AccountId { get; init; }
    public Guid EventId { get; init; }
    public long Generation { get; init; }
    public DateTimeOffset? GrantedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class VolunteerEmailApprovalKey
{
    public Guid EventId { get; set; }
    public required string NormalizedEmail { get; set; }
    public long Revision { get; set; }
}

public sealed class VolunteerEmailApproval
{
    public Guid Id { get; set; }
    public Guid EventId { get; set; }
    public required string NormalizedEmail { get; set; }
    public long Revision { get; set; }
    public Guid ApprovingAdministratorId { get; set; }
    public DateTimeOffset ApprovedAt { get; set; }
    public required string Disposition { get; set; }
    public Guid? AccountId { get; set; }
    public DateTimeOffset? ClaimedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class VolunteerEmailApprovalAttempt
{
    public Guid ActorAccountId { get; set; }
    public Guid AttemptId { get; set; }
    public Guid EventId { get; set; }
    public required string Email { get; set; }
    public required string NormalizedEmail { get; set; }
    public required string Outcome { get; set; }
    public Guid? ApprovalId { get; set; }
    public Guid? AccountId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

public sealed class PendingRegistration
{
    public Guid Id { get; set; }
    public required string Email { get; set; }
    public required string NormalizedEmail { get; set; }
    public required string PasswordHash { get; set; }
    public Guid StartRequestId { get; set; }
    public required string State { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? AccountId { get; set; }
    public AuthAccount? Account { get; set; }
    public List<VerificationChallenge> Challenges { get; set; } = [];
}

public sealed class VerificationChallenge
{
    public Guid Id { get; set; }
    public required string Purpose { get; set; }
    public Guid? PendingRegistrationId { get; set; }
    public PendingRegistration? PendingRegistration { get; set; }
    public Guid? AccountId { get; set; }
    public AuthAccount? Account { get; set; }
    public required string NormalizedEmail { get; set; }
    public required byte[] CodeHmac { get; set; }
    public int KeyVersion { get; set; }
    public Guid RequestId { get; set; }
    public string? SendOutcome { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public int FailedAttempts { get; set; }
    public DateTimeOffset? ConsumedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public List<VerificationFailure> Failures { get; set; } = [];
}

public sealed class VerificationFailure
{
    public Guid Id { get; set; }
    public Guid ChallengeId { get; set; }
    public VerificationChallenge Challenge { get; set; } = null!;
    public DateTimeOffset FailedAt { get; set; }
}

public sealed class TcuEmailVerification
{
    public Guid AccountId { get; set; }
    public AuthAccount Account { get; set; } = null!;
    public required string NormalizedEmail { get; set; }
    public DateTimeOffset VerifiedAt { get; set; }
}

public sealed class AdministratorSignInAudit
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public bool Succeeded { get; set; }
}

public sealed class RecoveryRequest
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public AuthAccount Account { get; set; } = null!;
    public required string NormalizedEmail { get; set; }
    public DateTimeOffset AcceptedAt { get; set; }
}

public sealed class AuthDbContext(DbContextOptions<AuthDbContext> options)
    : IdentityDbContext<AuthAccount, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<PendingRegistration> PendingRegistrations => Set<PendingRegistration>();
    public DbSet<VerificationChallenge> VerificationChallenges => Set<VerificationChallenge>();
    public DbSet<VerificationFailure> VerificationFailures => Set<VerificationFailure>();
    public DbSet<TcuEmailVerification> TcuEmailVerifications => Set<TcuEmailVerification>();
    public DbSet<AdministratorSignInAudit> AdministratorSignInAudits => Set<AdministratorSignInAudit>();
    public DbSet<RecoveryRequest> RecoveryRequests => Set<RecoveryRequest>();
    public DbSet<VolunteerEventAccess> VolunteerEventAccesses => Set<VolunteerEventAccess>();
    public DbSet<VolunteerEmailApprovalKey> VolunteerEmailApprovalKeys => Set<VolunteerEmailApprovalKey>();
    public DbSet<VolunteerEmailApproval> VolunteerEmailApprovals => Set<VolunteerEmailApproval>();
    public DbSet<VolunteerEmailApprovalAttempt> VolunteerEmailApprovalAttempts => Set<VolunteerEmailApprovalAttempt>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<AuthAccount>().HasIndex(x => x.NormalizedEmail).IsUnique();
        builder.Entity<VolunteerEventAccess>(entity =>
        {
            entity.HasKey(x => new { x.AccountId, x.EventId, x.Generation });
            entity.HasOne<AuthAccount>().WithMany().HasForeignKey(x => x.AccountId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("CK_VolunteerEventAccesses_Generation", "[Generation] >= 0");
                table.HasCheckConstraint("CK_VolunteerEventAccesses_Revocation",
                    "[RevokedAt] IS NULL OR ([GrantedAt] IS NOT NULL AND [RevokedAt] >= [GrantedAt])");
            });
        });
        builder.Entity<VolunteerEmailApprovalKey>(entity =>
        {
            entity.HasKey(x => new { x.EventId, x.NormalizedEmail });
            entity.Property(x => x.NormalizedEmail).HasMaxLength(256);
            entity.ToTable(table => table.HasCheckConstraint(
                "CK_VolunteerEmailApprovalKeys_Revision", "[Revision] >= 0"));
        });
        builder.Entity<VolunteerEmailApproval>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.NormalizedEmail).HasMaxLength(256);
            entity.Property(x => x.Disposition).HasMaxLength(32);
            entity.HasIndex(x => new { x.EventId, x.NormalizedEmail, x.Revision }).IsUnique();
            entity.HasIndex(x => new { x.EventId, x.NormalizedEmail }).IsUnique()
                .HasFilter("[Disposition] = 'OUTSTANDING'")
                .HasDatabaseName("UQ_VolunteerEmailApprovals_Outstanding");
            entity.HasOne<AuthAccount>().WithMany().HasForeignKey(x => x.AccountId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AuthAccount>().WithMany().HasForeignKey(x => x.ApprovingAdministratorId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.ToTable(table => table.HasCheckConstraint("CK_VolunteerEmailApprovals_Disposition",
                "[Disposition] IN ('OUTSTANDING', 'CLAIMED', 'REVOKED')"));
        });
        builder.Entity<VolunteerEmailApprovalAttempt>(entity =>
        {
            entity.HasKey(x => new { x.ActorAccountId, x.AttemptId });
            entity.Property(x => x.Email).HasMaxLength(256);
            entity.Property(x => x.NormalizedEmail).HasMaxLength(256);
            entity.Property(x => x.Outcome).HasMaxLength(32);
            entity.HasOne<AuthAccount>().WithMany().HasForeignKey(x => x.ActorAccountId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AuthAccount>().WithMany().HasForeignKey(x => x.AccountId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<VolunteerEmailApproval>().WithMany().HasForeignKey(x => x.ApprovalId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.ToTable(table => table.HasCheckConstraint("CK_VolunteerEmailApprovalAttempts_Outcome",
                "[Outcome] IN ('GRANTED', 'AWAITING_VERIFIED_SIGN_IN', 'EXISTING')"));
        });
        builder.Entity<PendingRegistration>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.StartRequestId).IsUnique();
            entity.HasIndex(x => x.AccountId).IsUnique().HasFilter("[AccountId] IS NOT NULL");
            entity.Property(x => x.Email).HasMaxLength(256);
            entity.Property(x => x.NormalizedEmail).HasMaxLength(256);
            entity.Property(x => x.State).HasMaxLength(32);
            entity.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<VerificationChallenge>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Purpose).HasMaxLength(32);
            entity.Property(x => x.NormalizedEmail).HasMaxLength(256);
            entity.Property(x => x.CodeHmac).HasMaxLength(32);
            entity.Property(x => x.SendOutcome).HasMaxLength(16);
            entity.HasOne(x => x.PendingRegistration).WithMany(x => x.Challenges).HasForeignKey(x => x.PendingRegistrationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.Purpose, x.PendingRegistrationId, x.RequestId }).IsUnique()
                .HasFilter("[PendingRegistrationId] IS NOT NULL");
            entity.HasIndex(x => new { x.Purpose, x.AccountId, x.RequestId }).IsUnique()
                .HasFilter("[AccountId] IS NOT NULL");
            entity.HasIndex(x => new { x.Purpose, x.PendingRegistrationId }).IsUnique()
                .HasFilter("[PendingRegistrationId] IS NOT NULL AND [ConsumedAt] IS NULL AND [SupersededAt] IS NULL");
            entity.HasIndex(x => new { x.Purpose, x.AccountId }).IsUnique()
                .HasFilter("[AccountId] IS NOT NULL AND [ConsumedAt] IS NULL AND [SupersededAt] IS NULL");
            entity.ToTable(table => table.HasCheckConstraint("CK_VerificationChallenge_Owner",
                "([Purpose] = 'ACCOUNT_REGISTRATION' AND [PendingRegistrationId] IS NOT NULL AND [AccountId] IS NULL) OR ([Purpose] = 'TCU_AFFILIATION' AND [AccountId] IS NOT NULL AND [PendingRegistrationId] IS NULL)"));
        });

        builder.Entity<VerificationFailure>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasOne(x => x.Challenge).WithMany(x => x.Failures).HasForeignKey(x => x.ChallengeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => x.FailedAt);
        });

        builder.Entity<TcuEmailVerification>(entity =>
        {
            entity.HasKey(x => x.AccountId);
            entity.Property(x => x.NormalizedEmail).HasMaxLength(256);
            entity.HasOne(x => x.Account).WithOne().HasForeignKey<TcuEmailVerification>(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AdministratorSignInAudit>(entity =>
        {
            entity.ToTable("AdministratorSignInAudits");
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.AccountId, item.OccurredAt });
            entity.Property(item => item.OccurredAt).HasColumnType("datetimeoffset");
        });

        builder.Entity<RecoveryRequest>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.NormalizedEmail).HasMaxLength(256);
            entity.Property(item => item.AcceptedAt).HasColumnType("datetimeoffset");
            entity.HasIndex(item => new { item.NormalizedEmail, item.AcceptedAt });
            entity.HasOne(item => item.Account).WithMany().HasForeignKey(item => item.AccountId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
