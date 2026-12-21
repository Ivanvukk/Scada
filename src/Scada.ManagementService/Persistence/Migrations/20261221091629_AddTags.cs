using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scada.ManagementService.Persistence.Migrations
{
    /// <inheritdoc />
    // SDS-CFG-66 — Creates tags with nullable DeviceId, FK, indexes
    public partial class AddTags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tags",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    TagType = table.Column<int>(type: "integer", nullable: false),
                    DataAccess = table.Column<int>(type: "integer", nullable: false),
                    DataType = table.Column<int>(type: "integer", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: true),
                    Address = table.Column<string>(type: "text", nullable: false),
                    EngineeringUnit = table.Column<string>(type: "text", nullable: false),
                    RawMin = table.Column<double>(type: "double precision", nullable: true),
                    RawMax = table.Column<double>(type: "double precision", nullable: true),
                    ScaledMin = table.Column<double>(type: "double precision", nullable: true),
                    ScaledMax = table.Column<double>(type: "double precision", nullable: true),
                    DecimalPlaces = table.Column<int>(type: "integer", nullable: false),
                    ScanRate = table.Column<int>(type: "integer", nullable: false),
                    Deadband = table.Column<double>(type: "double precision", nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ArchivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tags", x => x.Id);
                    table.ForeignKey(
                        name: "FK_tags_devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tags_DeviceId",
                table: "tags",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_tags_Name",
                table: "tags",
                column: "Name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tags");
        }
    }
}
