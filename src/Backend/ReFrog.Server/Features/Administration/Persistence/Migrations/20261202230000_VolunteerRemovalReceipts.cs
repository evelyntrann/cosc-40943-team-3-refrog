using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ReFrog.Server.Features.Administration.Persistence.Migrations;

[DbContext(typeof(AdmDbContext))]
[Migration("20261202230000_VolunteerRemovalReceipts")]
public sealed class VolunteerRemovalReceipts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "VolunteerRemovalReceipts",
            schema: "adm",
            columns: table => new
            {
                ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TargetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TargetKind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Choice = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Outcome = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                ConfirmationHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                BeforeState = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                AfterState = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Restricted = table.Column<bool>(type: "bit", nullable: true),
            },
            constraints: table => table.PrimaryKey("PK_VolunteerRemovalReceipts", row => new { row.ActorId, row.AttemptId }));
        migrationBuilder.CreateIndex(
            name: "IX_VolunteerRemovalReceipts_EventId_TargetId",
            schema: "adm",
            table: "VolunteerRemovalReceipts",
            columns: new[] { "EventId", "TargetId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "VolunteerRemovalReceipts", schema: "adm");
}
