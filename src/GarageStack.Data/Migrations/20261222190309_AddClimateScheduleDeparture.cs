using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GarageStack.Data.Migrations;

/// <inheritdoc />
public partial class _20261222190309_AddClimateScheduleDeparture : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "DepartureLeadMinutes",
            table: "ClimateSchedules",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "PlaceId",
            table: "ClimateSchedules",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_ClimateSchedules_PlaceId",
            table: "ClimateSchedules",
            column: "PlaceId");

        migrationBuilder.AddForeignKey(
            name: "FK_ClimateSchedules_CommutePlaces_PlaceId",
            table: "ClimateSchedules",
            column: "PlaceId",
            principalTable: "CommutePlaces",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_ClimateSchedules_CommutePlaces_PlaceId",
            table: "ClimateSchedules");

        migrationBuilder.DropIndex(
            name: "IX_ClimateSchedules_PlaceId",
            table: "ClimateSchedules");

        migrationBuilder.DropColumn(
            name: "DepartureLeadMinutes",
            table: "ClimateSchedules");

        migrationBuilder.DropColumn(
            name: "PlaceId",
            table: "ClimateSchedules");
    }
}
