using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FakeSurveyGenerator.Surveys.Persistence.Migrations;

public partial class _20261211112910_OutboxSequence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropPrimaryKey(
            name: "PK_OutboxMessages",
            schema: "surveys",
            table: "OutboxMessages");

        migrationBuilder.DropIndex(
            name: "IX_OutboxMessages_Unsent",
            schema: "surveys",
            table: "OutboxMessages");

        migrationBuilder.CreateSequence(
            name: "OutboxSequence",
            schema: "surveys");

        migrationBuilder.AlterColumn<string>(
            name: "OrderingKey",
            schema: "surveys",
            table: "OutboxMessages",
            type: "nvarchar(128)",
            maxLength: 128,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(200)",
            oldMaxLength: 200);

        migrationBuilder.AddColumn<long>(
            name: "SequenceNumber",
            schema: "surveys",
            table: "OutboxMessages",
            type: "bigint",
            nullable: false,
            defaultValueSql: "NEXT VALUE FOR [surveys].[OutboxSequence]");

        migrationBuilder.AlterColumn<long>(
            name: "SequenceNumber",
            schema: "surveys",
            table: "OutboxMessages",
            type: "bigint",
            nullable: false,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldDefaultValueSql: "NEXT VALUE FOR [surveys].[OutboxSequence]");

        migrationBuilder.AddPrimaryKey(
            name: "PK_OutboxMessages",
            schema: "surveys",
            table: "OutboxMessages",
            column: "SequenceNumber");

        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessages_Id",
            schema: "surveys",
            table: "OutboxMessages",
            column: "Id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessages_Unsent",
            schema: "surveys",
            table: "OutboxMessages",
            column: "SequenceNumber",
            filter: "[SentAt] IS NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropPrimaryKey(
            name: "PK_OutboxMessages",
            schema: "surveys",
            table: "OutboxMessages");

        migrationBuilder.DropIndex(
            name: "IX_OutboxMessages_Id",
            schema: "surveys",
            table: "OutboxMessages");

        migrationBuilder.DropIndex(
            name: "IX_OutboxMessages_Unsent",
            schema: "surveys",
            table: "OutboxMessages");

        migrationBuilder.DropColumn(
            name: "SequenceNumber",
            schema: "surveys",
            table: "OutboxMessages");

        migrationBuilder.AlterColumn<string>(
            name: "OrderingKey",
            schema: "surveys",
            table: "OutboxMessages",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(128)",
            oldMaxLength: 128);

        migrationBuilder.AddPrimaryKey(
            name: "PK_OutboxMessages",
            schema: "surveys",
            table: "OutboxMessages",
            column: "Id");

        migrationBuilder.DropSequence(
            name: "OutboxSequence",
            schema: "surveys");

        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessages_Unsent",
            schema: "surveys",
            table: "OutboxMessages",
            column: "OccurredAt",
            filter: "[SentAt] IS NULL");
    }
}
