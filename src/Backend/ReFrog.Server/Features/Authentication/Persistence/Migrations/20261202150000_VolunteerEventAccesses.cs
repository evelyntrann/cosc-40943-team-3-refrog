using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ReFrog.Server.Features.Authentication.Persistence.Migrations;

[DbContext(typeof(AuthDbContext))]
[Migration("20261202150000_VolunteerEventAccesses")]
public sealed class VolunteerEventAccesses : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.CreateTable(
            name: "VolunteerEventAccesses",
            columns: table => new
            {
                AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Generation = table.Column<long>(type: "bigint", nullable: false),
                GrantedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VolunteerEventAccesses", row => new { row.AccountId, row.EventId, row.Generation });
                table.ForeignKey(
                    name: "FK_VolunteerEventAccesses_AspNetUsers_AccountId",
                    column: row => row.AccountId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_VolunteerEventAccesses_Generation", "[Generation] >= 0");
                table.CheckConstraint("CK_VolunteerEventAccesses_Revocation",
                    "[RevokedAt] IS NULL OR ([GrantedAt] IS NOT NULL AND [RevokedAt] >= [GrantedAt])");
            });

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "VolunteerEventAccesses");
}
