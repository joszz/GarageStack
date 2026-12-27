using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GarageStack.Data.Migrations;

/// <inheritdoc />
public partial class _20261225232436_AddClimateScheduleSkip : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "AnnouncedRunUtc",
            table: "ClimateSchedules",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "SkippedRunUtc",
            table: "ClimateSchedules",
            type: "timestamp with time zone",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "AnnouncedRunUtc",
            table: "ClimateSchedules");

        migrationBuilder.DropColumn(
            name: "SkippedRunUtc",
            table: "ClimateSchedules");
    }
}
