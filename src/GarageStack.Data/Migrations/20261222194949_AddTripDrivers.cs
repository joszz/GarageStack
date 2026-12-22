using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GarageStack.Data.Migrations;

/// <inheritdoc />
public partial class _20261222194949_AddTripDrivers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "DriverId",
            table: "Trips",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "DriverIsManual",
            table: "Trips",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<List<int>>(
            name: "OnBoardDriverIds",
            table: "Trips",
            type: "integer[]",
            nullable: false,
            defaultValueSql: "'{}'::integer[]");

        migrationBuilder.AddColumn<List<string>>(
            name: "PhoneTrackerIds",
            table: "Trips",
            type: "text[]",
            nullable: false,
            defaultValueSql: "'{}'::text[]");

        migrationBuilder.CreateTable(
            name: "VehicleDrivers",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                VehicleId = table.Column<int>(type: "integer", nullable: false),
                Name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                TrackerIds = table.Column<List<string>>(type: "text[]", nullable: false, defaultValueSql: "'{}'::text[]")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VehicleDrivers", x => x.Id);
                table.ForeignKey(
                    name: "FK_VehicleDrivers_Vehicles_VehicleId",
                    column: x => x.VehicleId,
                    principalTable: "Vehicles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Trips_DriverId",
            table: "Trips",
            column: "DriverId");

        migrationBuilder.CreateIndex(
            name: "IX_VehicleDrivers_VehicleId",
            table: "VehicleDrivers",
            column: "VehicleId");

        migrationBuilder.AddForeignKey(
            name: "FK_Trips_VehicleDrivers_DriverId",
            table: "Trips",
            column: "DriverId",
            principalTable: "VehicleDrivers",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Trips_VehicleDrivers_DriverId",
            table: "Trips");

        migrationBuilder.DropTable(
            name: "VehicleDrivers");

        migrationBuilder.DropIndex(
            name: "IX_Trips_DriverId",
            table: "Trips");

        migrationBuilder.DropColumn(
            name: "DriverId",
            table: "Trips");

        migrationBuilder.DropColumn(
            name: "DriverIsManual",
            table: "Trips");

        migrationBuilder.DropColumn(
            name: "OnBoardDriverIds",
            table: "Trips");

        migrationBuilder.DropColumn(
            name: "PhoneTrackerIds",
            table: "Trips");
    }
}
