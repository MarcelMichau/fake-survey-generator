using System;
using Microsoft.EntityFrameworkCore.Migrations;
using FakeSurveyGenerator.Modularity.Persistence;

#nullable disable

namespace FakeSurveyGenerator.ModuleName.Persistence.Migrations;

public partial class _20261203162127_InitialModuleName : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "modulename");

        migrationBuilder.CreateSequence(
            name: "OutboxSequence",
            schema: "modulename");

        migrationBuilder.CreateTable(
            name: "AuditEntries",
            schema: "modulename",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Action = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                EntityType = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                EntityId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ActorId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ActorType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                ClientAppId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                OnBehalfOfId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                Changes = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                TraceId = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuditEntries", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "InboxMessages",
            schema: "modulename",
            columns: table => new
            {
                MessageId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Handler = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ProcessedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InboxMessages", x => new { x.MessageId, x.Handler });
            });

        migrationBuilder.CreateTable(
            name: "OutboxMessages",
            schema: "modulename",
            columns: table => new
            {
                SequenceNumber = table.Column<long>(type: "bigint", nullable: false),
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Type = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Payload = table.Column<string>(type: "nvarchar(max)", nullable: false),
                OrderingKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                InitiatedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                TraceParent = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                SentAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                Attempts = table.Column<int>(type: "int", nullable: false),
                LastError = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OutboxMessages", x => x.SequenceNumber);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AuditEntries_EntityType_EntityId",
            schema: "modulename",
            table: "AuditEntries",
            columns: new[] { "EntityType", "EntityId" });

        migrationBuilder.CreateIndex(
            name: "IX_AuditEntries_OccurredAt",
            schema: "modulename",
            table: "AuditEntries",
            column: "OccurredAt");

        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessages_Id",
            schema: "modulename",
            table: "OutboxMessages",
            column: "Id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessages_Unsent",
            schema: "modulename",
            table: "OutboxMessages",
            column: "SequenceNumber",
            filter: "[SentAt] IS NULL");

        migrationBuilder.GrantRuntimeAccess("modulename");
        migrationBuilder.MakeAuditEntriesInsertOnly("modulename");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RevokeAuditEntriesRestriction("modulename");
        migrationBuilder.RevokeRuntimeAccess("modulename");

        migrationBuilder.DropTable(
            name: "AuditEntries",
            schema: "modulename");

        migrationBuilder.DropTable(
            name: "InboxMessages",
            schema: "modulename");

        migrationBuilder.DropTable(
            name: "OutboxMessages",
            schema: "modulename");

        migrationBuilder.DropSequence(
            name: "OutboxSequence",
            schema: "modulename");
    }
}
