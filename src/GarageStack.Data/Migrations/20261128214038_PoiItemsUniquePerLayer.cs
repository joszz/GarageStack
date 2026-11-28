using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GarageStack.Data.Migrations;

/// <inheritdoc />
public partial class _20261128214038_PoiItemsUniquePerLayer : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_PoiItems_Source_ExternalId",
            table: "PoiItems");

        migrationBuilder.CreateIndex(
            name: "IX_PoiItems_Source_PoiType_ExternalId",
            table: "PoiItems",
            columns: new[] { "Source", "PoiType", "ExternalId" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_PoiItems_Source_PoiType_ExternalId",
            table: "PoiItems");

        // The old index holds one row per id across the layers: keep the first one stored.
        migrationBuilder.Sql("""
            DELETE FROM "PoiItems" later
            USING "PoiItems" earlier
            WHERE later."Source" = earlier."Source"
              AND later."ExternalId" = earlier."ExternalId"
              AND later."Id" > earlier."Id";
            """);

        migrationBuilder.CreateIndex(
            name: "IX_PoiItems_Source_ExternalId",
            table: "PoiItems",
            columns: new[] { "Source", "ExternalId" },
            unique: true);
    }
}
