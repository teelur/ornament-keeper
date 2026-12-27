using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrnamentKeeper.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261227162147_AddOrnaments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Series",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                CollectionId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                NormalizedName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Series", x => x.Id);
                table.UniqueConstraint("AK_Series_Id_CollectionId", x => new { x.Id, x.CollectionId });
                table.ForeignKey(
                    name: "FK_Series_Collections_CollectionId",
                    column: x => x.CollectionId,
                    principalTable: "Collections",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Ornaments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                CollectionId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Year = table.Column<int>(type: "integer", nullable: true),
                SeriesId = table.Column<Guid>(type: "uuid", nullable: true),
                NumberInSeries = table.Column<int>(type: "integer", nullable: true),
                IsSpecialEdition = table.Column<bool>(type: "boolean", nullable: false),
                EditionName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                ItemNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                AddedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Ornaments", x => x.Id);
                table.ForeignKey(
                    name: "FK_Ornaments_Collections_CollectionId",
                    column: x => x.CollectionId,
                    principalTable: "Collections",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Ornaments_Series_SeriesId_CollectionId",
                    columns: x => new { x.SeriesId, x.CollectionId },
                    principalTable: "Series",
                    principalColumns: new[] { "Id", "CollectionId" });
            });

        migrationBuilder.CreateIndex(
            name: "IX_Ornaments_CollectionId",
            table: "Ornaments",
            column: "CollectionId");

        migrationBuilder.CreateIndex(
            name: "IX_Ornaments_SeriesId_CollectionId",
            table: "Ornaments",
            columns: new[] { "SeriesId", "CollectionId" });

        migrationBuilder.CreateIndex(
            name: "IX_Series_CollectionId_NormalizedName",
            table: "Series",
            columns: new[] { "CollectionId", "NormalizedName" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Ornaments");

        migrationBuilder.DropTable(
            name: "Series");
    }
}
