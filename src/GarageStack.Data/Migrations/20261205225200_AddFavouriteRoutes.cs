using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GarageStack.Data.Migrations;

/// <inheritdoc />
public partial class _20261205225200_AddFavouriteRoutes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FavouriteRoutes",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                VehicleId = table.Column<int>(type: "integer", nullable: false),
                Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                StartLatitude = table.Column<double>(type: "double precision", nullable: false),
                StartLongitude = table.Column<double>(type: "double precision", nullable: false),
                EndLatitude = table.Column<double>(type: "double precision", nullable: false),
                EndLongitude = table.Column<double>(type: "double precision", nullable: false),
                RadiusMeters = table.Column<int>(type: "integer", nullable: false),
                BothWays = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FavouriteRoutes", x => x.Id);
                table.ForeignKey(
                    name: "FK_FavouriteRoutes_Vehicles_VehicleId",
                    column: x => x.VehicleId,
                    principalTable: "Vehicles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_FavouriteRoutes_VehicleId",
            table: "FavouriteRoutes",
            column: "VehicleId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FavouriteRoutes");
    }
}
