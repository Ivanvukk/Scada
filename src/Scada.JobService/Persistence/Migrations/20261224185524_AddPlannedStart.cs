using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scada.JobService.Persistence.Migrations
{
    /// <inheritdoc />
    // SDS-JOB-127 — Adds planned_start with 00:00 for existing rows
    public partial class AddPlannedStart : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<TimeOnly>(
                name: "planned_start",
                table: "jobs",
                type: "time",
                nullable: false,
                defaultValue: new TimeOnly(0, 0, 0));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "planned_start",
                table: "jobs");
        }
    }
}
