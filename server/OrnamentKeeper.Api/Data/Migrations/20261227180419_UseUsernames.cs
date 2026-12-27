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
        // with a number added if two are the same.
        migrationBuilder.Sql(
            """
            UPDATE "AspNetUsers" AS u
            SET "UserName" = n.name, "NormalizedUserName" = upper(n.name)
            FROM (
                SELECT "Id", base || CASE WHEN place = 1 THEN '' ELSE place::text END AS name
                FROM (
                    SELECT "Id", base, row_number() OVER (PARTITION BY lower(base) ORDER BY "Id") AS place
                    FROM (
                        SELECT
                            "Id",
                            regexp_replace(split_part("UserName", '@', 1), '[^A-Za-z0-9._-]', '', 'g') AS base
                        FROM "AspNetUsers"
                        WHERE "UserName" LIKE '%@%'
                    ) AS cleaned
                ) AS numbered
            ) AS n
            WHERE u."Id" = n."Id";
            """
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The usernames still work, so there is nothing to undo.
    }
}
