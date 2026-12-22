using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scada.ManagementService.Persistence.Migrations
{
    /// <inheritdoc />
    // SDS-MD-18 — Creates machine_descriptions with restricted FK to devices
    public partial class AddMachineDescriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "machine_descriptions",
                columns: table => new
                {
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Content = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_machine_descriptions", x => x.DeviceId);
                    table.ForeignKey(
                        name: "FK_machine_descriptions_devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "machine_descriptions");
        }
    }
}
