using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrnamentKeeper.Api.Data.Migrations;

/// <inheritdoc />
public partial class AddRestoreTests : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsTest",
            table: "BackupRuns",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "Ornaments",
            table: "BackupRuns",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "Photos",
            table: "BackupRuns",
            type: "integer",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "IsTest",
            table: "BackupRuns");

        migrationBuilder.DropColumn(
            name: "Ornaments",
            table: "BackupRuns");

        migrationBuilder.DropColumn(
            name: "Photos",
            table: "BackupRuns");
    }
}
