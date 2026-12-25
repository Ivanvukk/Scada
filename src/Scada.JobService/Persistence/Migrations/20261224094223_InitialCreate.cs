using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scada.JobService.Persistence.Migrations
{
    /// <inheritdoc />
    // SDS-JOB-08 — Creates the jobs table and its PlannedDay index
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "jobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlannedDay = table.Column<DateOnly>(type: "date", nullable: false),
                    JobName = table.Column<string>(type: "text", nullable: false),
                    JobDescription = table.Column<string>(type: "text", nullable: false),
                    CustomerName = table.Column<string>(type: "text", nullable: false),
                    ProductionDatasetName = table.Column<string>(type: "text", nullable: false),
                    ProductionDatasetDescription = table.Column<string>(type: "text", nullable: false),
                    Material = table.Column<string>(type: "text", nullable: false),
                    ProductName = table.Column<string>(type: "text", nullable: false),
                    ProductDescription = table.Column<string>(type: "text", nullable: false),
                    ContinueAtJobEnd = table.Column<bool>(type: "boolean", nullable: false),
                    MouldId = table.Column<string>(type: "text", nullable: false),
                    NominalParts = table.Column<long>(type: "bigint", nullable: false),
                    NominalBoxParts = table.Column<long>(type: "bigint", nullable: false),
                    ExpectedCycleTime = table.Column<double>(type: "double precision", nullable: false),
                    NumCavities = table.Column<int>(type: "integer", nullable: false),
                    SendState = table.Column<int>(type: "integer", nullable: false),
                    SentAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SendFailureReason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_jobs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_jobs_PlannedDay",
                table: "jobs",
                column: "PlannedDay");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "jobs");
        }
    }
}
