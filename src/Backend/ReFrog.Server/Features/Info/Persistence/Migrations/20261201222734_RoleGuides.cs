using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ReFrog.Server.Features.Info.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RoleGuides : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EventGuidelines",
                schema: "info",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TargetRole = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SummaryText = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    DetailedStepsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    RulesSummary = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    FaqsJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventGuidelines", x => x.Id);
                    table.CheckConstraint("CK_EventGuideline_Faqs", "ISJSON([FaqsJson], ARRAY) = 1");
                    table.CheckConstraint("CK_EventGuideline_Role", "[TargetRole] COLLATE Latin1_General_100_BIN2 IN ('DONOR', 'SHOPPER', 'VOLUNTEER') AND DATALENGTH([TargetRole]) = 2 * LEN([TargetRole])");
                    table.CheckConstraint("CK_EventGuideline_Steps", "ISJSON([DetailedStepsJson], ARRAY) = 1");
                    table.ForeignKey(
                        name: "FK_EventGuidelines_ReFrogEvents_EventId",
                        column: x => x.EventId,
                        principalSchema: "info",
                        principalTable: "ReFrogEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EventGuidelines_EventId_TargetRole",
                schema: "info",
                table: "EventGuidelines",
                columns: new[] { "EventId", "TargetRole" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EventGuidelines",
                schema: "info");
        }
    }
}
