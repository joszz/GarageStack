using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GarageStack.Data.Migrations;

/// <inheritdoc />
public partial class _20261129172112_AddClimateRuns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<double>(
            name: "ClimateRunMinutes",
            table: "VehicleSettings",
            type: "double precision",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ClimateRuns",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                VehicleId = table.Column<int>(type: "integer", nullable: false),
                Mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Until = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CycleStartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Restarts = table.Column<int>(type: "integer", nullable: false),
                EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                EndReason = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                EndDetail = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                Version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ClimateRuns", x => x.Id);
                table.ForeignKey(
                    name: "FK_ClimateRuns_Vehicles_VehicleId",
                    column: x => x.VehicleId,
                    principalTable: "Vehicles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ClimateRuns_VehicleId",
            table: "ClimateRuns",
            column: "VehicleId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ClimateRuns");

        migrationBuilder.DropColumn(
            name: "ClimateRunMinutes",
            table: "VehicleSettings");
    }
}
