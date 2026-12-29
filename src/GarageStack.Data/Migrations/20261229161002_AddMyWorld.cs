using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GarageStack.Data.Migrations;

/// <inheritdoc />
public partial class _20261229161002_AddMyWorld : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ChargeAwaySearches",
            columns: table => new
            {
                VehicleId = table.Column<int>(type: "integer", nullable: false),
                HomeWasSaved = table.Column<bool>(type: "boolean", nullable: false),
                SearchedUntil = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                FoundAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                Latitude = table.Column<double>(type: "double precision", nullable: true),
                Longitude = table.Column<double>(type: "double precision", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ChargeAwaySearches", x => x.VehicleId);
                table.ForeignKey(
                    name: "FK_ChargeAwaySearches_Vehicles_VehicleId",
                    column: x => x.VehicleId,
                    principalTable: "Vehicles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "TownAreas",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                TownKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                Region = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                RegionCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                CountryCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                MinLatitude = table.Column<double>(type: "double precision", nullable: false),
                MaxLatitude = table.Column<double>(type: "double precision", nullable: false),
                MinLongitude = table.Column<double>(type: "double precision", nullable: false),
                MaxLongitude = table.Column<double>(type: "double precision", nullable: false),
                OutlineJson = table.Column<string>(type: "text", nullable: true),
                IsBox = table.Column<bool>(type: "boolean", nullable: false),
                IsCoastal = table.Column<bool>(type: "boolean", nullable: true),
                FetchedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TownAreas", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "TownCollections",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                VehicleId = table.Column<int>(type: "integer", nullable: false),
                Name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                TownKeys = table.Column<List<string>>(type: "text[]", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TownCollections", x => x.Id);
                table.ForeignKey(
                    name: "FK_TownCollections_Vehicles_VehicleId",
                    column: x => x.VehicleId,
                    principalTable: "Vehicles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "TownMarks",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                VehicleId = table.Column<int>(type: "integer", nullable: false),
                TownKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                PhotoId = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TownMarks", x => x.Id);
                table.ForeignKey(
                    name: "FK_TownMarks_Vehicles_VehicleId",
                    column: x => x.VehicleId,
                    principalTable: "Vehicles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "TripKeepsakes",
            columns: table => new
            {
                VehicleId = table.Column<int>(type: "integer", nullable: false),
                TripId = table.Column<long>(type: "bigint", nullable: false),
                Title = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                Style = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                PhotoId = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TripKeepsakes", x => new { x.VehicleId, x.TripId });
                table.ForeignKey(
                    name: "FK_TripKeepsakes_Vehicles_VehicleId",
                    column: x => x.VehicleId,
                    principalTable: "Vehicles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "TripTraces",
            columns: table => new
            {
                VehicleId = table.Column<int>(type: "integer", nullable: false),
                TripId = table.Column<long>(type: "bigint", nullable: false),
                Stamp = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                Cells = table.Column<long[]>(type: "bigint[]", nullable: false),
                LowestM = table.Column<double>(type: "double precision", nullable: true),
                HighestM = table.Column<double>(type: "double precision", nullable: true),
                DarkShare = table.Column<double>(type: "double precision", nullable: false),
                Route = table.Column<double[]>(type: "double precision[]", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TripTraces", x => new { x.VehicleId, x.TripId });
                table.ForeignKey(
                    name: "FK_TripTraces_Vehicles_VehicleId",
                    column: x => x.VehicleId,
                    principalTable: "Vehicles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "WorldPhotos",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                VehicleId = table.Column<int>(type: "integer", nullable: false),
                ContentType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Content = table.Column<byte[]>(type: "bytea", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WorldPhotos", x => x.Id);
                table.ForeignKey(
                    name: "FK_WorldPhotos_Vehicles_VehicleId",
                    column: x => x.VehicleId,
                    principalTable: "Vehicles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_TownAreas_TownKey",
            table: "TownAreas",
            column: "TownKey");

        migrationBuilder.CreateIndex(
            name: "IX_TownCollections_VehicleId",
            table: "TownCollections",
            column: "VehicleId");

        migrationBuilder.CreateIndex(
            name: "IX_TownMarks_VehicleId_TownKey",
            table: "TownMarks",
            columns: new[] { "VehicleId", "TownKey" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_WorldPhotos_VehicleId",
            table: "WorldPhotos",
            column: "VehicleId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ChargeAwaySearches");

        migrationBuilder.DropTable(
            name: "TownAreas");

        migrationBuilder.DropTable(
            name: "TownCollections");

        migrationBuilder.DropTable(
            name: "TownMarks");

        migrationBuilder.DropTable(
            name: "TripKeepsakes");

        migrationBuilder.DropTable(
            name: "TripTraces");

        migrationBuilder.DropTable(
            name: "WorldPhotos");
    }
}
