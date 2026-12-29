using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrnamentKeeper.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261229235304_AddBackupRuns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "BackupRuns",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Succeeded = table.Column<bool>(type: "boolean", nullable: true),
                StoredBytes = table.Column<long>(type: "bigint", nullable: true),
                Error = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BackupRuns", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_BackupRuns_RequestedAt",
            table: "BackupRuns",
            column: "RequestedAt");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "BackupRuns");
    }
}
