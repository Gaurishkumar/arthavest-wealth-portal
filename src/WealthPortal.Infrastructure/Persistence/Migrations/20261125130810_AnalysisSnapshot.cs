using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WealthPortal.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AnalysisSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AnalyzedThrough",
                table: "TicketAnalyses",
                type: "datetimeoffset",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AnalyzedThrough",
                table: "TicketAnalyses");
        }
    }
}
