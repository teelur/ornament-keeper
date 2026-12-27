using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrnamentKeeper.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261227175523_AddPasswordLinks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "PasswordLinkExpiresAt",
            table: "AspNetUsers",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PasswordLinkHash",
            table: "AspNetUsers",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUsers_PasswordLinkHash",
            table: "AspNetUsers",
            column: "PasswordLinkHash",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_AspNetUsers_PasswordLinkHash",
            table: "AspNetUsers");

        migrationBuilder.DropColumn(
            name: "PasswordLinkExpiresAt",
            table: "AspNetUsers");

        migrationBuilder.DropColumn(
            name: "PasswordLinkHash",
            table: "AspNetUsers");
    }
}
