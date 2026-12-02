using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ReFrog.Server.Features.Volunteer.Persistence.Migrations;

[DbContext(typeof(VolDbContext))]
[Migration("20261202160000_VolunteerAccessRequests")]
public sealed class VolunteerAccessRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "VolunteerAccessRequests", schema: "vol",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Generation = table.Column<long>(type: "bigint", nullable: false),
                Status = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                RequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                StatusChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VolunteerAccessRequests", row => row.Id);
                table.CheckConstraint("CK_VolunteerAccessRequest_Status", "[Status] IN ('PENDING', 'APPROVED', 'DECLINED')");
            });

        migrationBuilder.CreateTable(
            name: "VolunteerAccessAttempts", schema: "vol",
            columns: table => new
            {
                AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventYear = table.Column<int>(type: "int", nullable: false),
                RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Generation = table.Column<long>(type: "bigint", nullable: false),
                Outcome = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                RecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VolunteerAccessAttempts", row => new { row.AccountId, row.AttemptId });
                table.CheckConstraint("CK_VolunteerAccessAttempt_Outcome", "[Outcome] IN ('CREATED', 'EXISTING')");
                table.ForeignKey("FK_VolunteerAccessAttempts_VolunteerAccessRequests_RequestId",
                    row => row.RequestId, "VolunteerAccessRequests", "Id", principalSchema: "vol",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "UQ_VolunteerAccessRequest_Account_Event_Generation", schema: "vol",
            table: "VolunteerAccessRequests", columns: new[] { "AccountId", "EventId", "Generation" }, unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_VolunteerAccessRequests_EventId_Status", schema: "vol",
            table: "VolunteerAccessRequests", columns: new[] { "EventId", "Status" });
        migrationBuilder.CreateIndex(
            name: "IX_VolunteerAccessAttempts_RequestId", schema: "vol",
            table: "VolunteerAccessAttempts", column: "RequestId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "VolunteerAccessAttempts", schema: "vol");
        migrationBuilder.DropTable(name: "VolunteerAccessRequests", schema: "vol");
    }
}
