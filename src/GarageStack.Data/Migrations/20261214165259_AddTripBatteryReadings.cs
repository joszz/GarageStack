using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GarageStack.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTripBatteryReadings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "BatteryEndHvSocKwh",
                table: "Trips",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "BatteryEndHvTotalCapacityKwh",
                table: "Trips",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "BatteryEndSocPercent",
                table: "Trips",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "BatteryStartHvSocKwh",
                table: "Trips",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "BatteryStartHvTotalCapacityKwh",
                table: "Trips",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "BatteryStartSocPercent",
                table: "Trips",
                type: "double precision",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BatteryEndHvSocKwh",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "BatteryEndHvTotalCapacityKwh",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "BatteryEndSocPercent",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "BatteryStartHvSocKwh",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "BatteryStartHvTotalCapacityKwh",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "BatteryStartSocPercent",
                table: "Trips");
        }
    }
}
