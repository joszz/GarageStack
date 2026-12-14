using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GarageStack.Data.Migrations;

/// <inheritdoc />
public partial class _20261211203947_AddAutoLockRules : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AutoLockRules",
            columns: table => new
            {
                VehicleId = table.Column<int>(type: "integer", nullable: false),
                Enabled = table.Column<bool>(type: "boolean", nullable: false),
                DelayMinutes = table.Column<int>(type: "integer", nullable: false),
                UsePhone = table.Column<bool>(type: "boolean", nullable: false),
                PhoneDistanceMeters = table.Column<int>(type: "integer", nullable: false),
                HandledParkedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                LastRunAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                LastOutcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                LastTrigger = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                LastDetail = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                Version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AutoLockRules", x => x.VehicleId);
                table.ForeignKey(
                    name: "FK_AutoLockRules_Vehicles_VehicleId",
                    column: x => x.VehicleId,
                    principalTable: "Vehicles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AutoLockRules");
    }
}
