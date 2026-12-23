using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GarageStack.Data.Migrations;

/// <inheritdoc />
public partial class _20261222213734_AddVehicleTyres : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "VehicleTyres",
            columns: table => new
            {
                VehicleId = table.Column<int>(type: "integer", nullable: false),
                Fitted = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                FittedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                LogItemId = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VehicleTyres", x => x.VehicleId);
                table.ForeignKey(
                    name: "FK_VehicleTyres_MaintenanceItems_LogItemId",
                    column: x => x.LogItemId,
                    principalTable: "MaintenanceItems",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_VehicleTyres_Vehicles_VehicleId",
                    column: x => x.VehicleId,
                    principalTable: "Vehicles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_VehicleTyres_LogItemId",
            table: "VehicleTyres",
            column: "LogItemId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "VehicleTyres");
    }
}
