using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrnamentKeeper.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261227180419_UseUsernames : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // People used to sign in with an email address. Their username becomes the part before the @,
        // with a number added if that is taken.
        migrationBuilder.Sql(
            """
            DO $$
            DECLARE
                account record;
                base text;
                name text;
                number int;
            BEGIN
                FOR account IN
                    SELECT "Id", "UserName" FROM "AspNetUsers" WHERE "UserName" LIKE '%@%' ORDER BY "Id"
                LOOP
                    base := regexp_replace(split_part(account."UserName", '@', 1), '[^A-Za-z0-9._-]', '', 'g');
                    name := base;
                    number := 1;
                    WHILE name = '' OR EXISTS (
                        SELECT 1 FROM "AspNetUsers"
                        WHERE "NormalizedUserName" = upper(name) AND "Id" <> account."Id"
                    ) LOOP
                        number := number + 1;
                        name := base || number;
                    END LOOP;
                    UPDATE "AspNetUsers"
                    SET "UserName" = name, "NormalizedUserName" = upper(name)
                    WHERE "Id" = account."Id";
                END LOOP;
            END $$;
            """
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The usernames still work, so there is nothing to undo.
    }
}
