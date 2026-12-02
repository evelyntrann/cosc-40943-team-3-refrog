using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ReFrog.Server.Features.Authentication.Persistence.Migrations;

[DbContext(typeof(AuthDbContext))]
[Migration("20261202220000_VolunteerEmailApprovals")]
public sealed class VolunteerEmailApprovals : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "VolunteerEmailApprovalKeys",
            columns: table => new
            {
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                NormalizedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                Revision = table.Column<long>(type: "bigint", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VolunteerEmailApprovalKeys", row => new { row.EventId, row.NormalizedEmail });
                table.CheckConstraint("CK_VolunteerEmailApprovalKeys_Revision", "[Revision] >= 0");
            });

        migrationBuilder.CreateTable(
            name: "VolunteerEmailApprovals",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                NormalizedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                Revision = table.Column<long>(type: "bigint", nullable: false),
                ApprovingAdministratorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ApprovedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Disposition = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ClaimedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VolunteerEmailApprovals", row => row.Id);
                table.ForeignKey(
                    name: "FK_VolunteerEmailApprovals_AspNetUsers_AccountId",
                    column: row => row.AccountId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_VolunteerEmailApprovals_AspNetUsers_ApprovingAdministratorId",
                    column: row => row.ApprovingAdministratorId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_VolunteerEmailApprovals_Disposition",
                    "[Disposition] IN ('OUTSTANDING', 'CLAIMED', 'REVOKED')");
            });

        migrationBuilder.CreateTable(
            name: "VolunteerEmailApprovalAttempts",
            columns: table => new
            {
                ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                NormalizedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                Outcome = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                ApprovalId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                RecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VolunteerEmailApprovalAttempts", row =>
                    new { row.ActorAccountId, row.AttemptId });
                table.ForeignKey(
                    name: "FK_VolunteerEmailApprovalAttempts_AspNetUsers_AccountId",
                    column: row => row.AccountId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_VolunteerEmailApprovalAttempts_AspNetUsers_ActorAccountId",
                    column: row => row.ActorAccountId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_VolunteerEmailApprovalAttempts_VolunteerEmailApprovals_ApprovalId",
                    column: row => row.ApprovalId,
                    principalTable: "VolunteerEmailApprovals",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_VolunteerEmailApprovalAttempts_Outcome",
                    "[Outcome] IN ('GRANTED', 'AWAITING_VERIFIED_SIGN_IN', 'EXISTING')");
            });

        migrationBuilder.CreateIndex("IX_VolunteerEmailApprovals_AccountId", "VolunteerEmailApprovals", "AccountId");
        migrationBuilder.CreateIndex("IX_VolunteerEmailApprovals_ApprovingAdministratorId",
            "VolunteerEmailApprovals", "ApprovingAdministratorId");
        migrationBuilder.CreateIndex("IX_VolunteerEmailApprovals_EventId_NormalizedEmail_Revision",
            "VolunteerEmailApprovals", new[] { "EventId", "NormalizedEmail", "Revision" }, unique: true);
        migrationBuilder.CreateIndex("UQ_VolunteerEmailApprovals_Outstanding", "VolunteerEmailApprovals",
            new[] { "EventId", "NormalizedEmail" }, unique: true, filter: "[Disposition] = 'OUTSTANDING'");
        migrationBuilder.CreateIndex("IX_VolunteerEmailApprovalAttempts_AccountId",
            "VolunteerEmailApprovalAttempts", "AccountId");
        migrationBuilder.CreateIndex("IX_VolunteerEmailApprovalAttempts_ApprovalId",
            "VolunteerEmailApprovalAttempts", "ApprovalId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("VolunteerEmailApprovalAttempts");
        migrationBuilder.DropTable("VolunteerEmailApprovalKeys");
        migrationBuilder.DropTable("VolunteerEmailApprovals");
    }
}
