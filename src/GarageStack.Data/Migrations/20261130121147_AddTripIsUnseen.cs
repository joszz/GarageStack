using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GarageStack.Data.Migrations;

/// <inheritdoc />
public partial class _20261130121147_AddTripIsUnseen : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsUnseen",
            table: "Trips",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        // The trips saved so far, as UnseenTrip.IsUnseen reads them: fewer than two points without
        // a source (the car's own fixes) or from a phone. One trip at a time, so points that are
        // not JSON (the app reads those as none) leave that trip as it is instead of failing the
        // migration.
        migrationBuilder.Sql("""
            DO $$
            DECLARE trip record;
            BEGIN
                FOR trip IN SELECT "Id", "PointsJson" FROM "Trips" LOOP
                    BEGIN
                        UPDATE "Trips" SET "IsUnseen" = TRUE
                        WHERE "Id" = trip."Id"
                          AND jsonb_array_length(jsonb_path_query_array(
                                trip."PointsJson"::jsonb,
                                '$[*] ? (!exists(@.Source) || @.Source == "phone")')) < 2;
                    EXCEPTION WHEN others THEN
                        NULL;
                    END;
                END LOOP;
            END $$;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "IsUnseen",
            table: "Trips");
    }
}
