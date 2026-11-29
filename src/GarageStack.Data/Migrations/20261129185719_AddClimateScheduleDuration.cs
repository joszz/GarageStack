using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GarageStack.Data.Migrations;

/// <inheritdoc />
public partial class _20261129185719_AddClimateScheduleDuration : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "DurationMinutes",
            table: "ClimateSchedules",
            type: "integer",
            nullable: false,
            // The car's own 10 minutes, as every schedule ran before it had a length.
            defaultValue: 10);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "DurationMinutes",
            table: "ClimateSchedules");
    }
}
