using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrnamentKeeper.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261227214629_AddPriceAndOwner : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Owner",
            table: "Ornaments",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "Price",
            table: "Ornaments",
            type: "numeric(10,2)",
            precision: 10,
            scale: 2,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Owner",
            table: "Ornaments");

        migrationBuilder.DropColumn(
            name: "Price",
            table: "Ornaments");
    }
}
