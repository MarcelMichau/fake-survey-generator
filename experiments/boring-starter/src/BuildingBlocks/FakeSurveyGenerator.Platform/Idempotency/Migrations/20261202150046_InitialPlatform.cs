using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FakeSurveyGenerator.Platform.Idempotency.Migrations;

public partial class _20261202150046_InitialPlatform : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "platform");

        migrationBuilder.CreateTable(
            name: "IdempotencyRecords",
            schema: "platform",
            columns: table => new
            {
                CallerId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                RequestHash = table.Column<string>(type: "nchar(64)", fixedLength: true, maxLength: 64, nullable: false),
                State = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                LeaseUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ResponseStatus = table.Column<int>(type: "int", nullable: true),
                ResponseHeaders = table.Column<string>(type: "nvarchar(max)", nullable: true),
                ResponseBody = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IdempotencyRecords", x => new { x.CallerId, x.Key });
            });

        migrationBuilder.CreateIndex(
            name: "IX_IdempotencyRecords_ExpiresAt",
            schema: "platform",
            table: "IdempotencyRecords",
            column: "ExpiresAt");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "IdempotencyRecords",
            schema: "platform");
    }
}
