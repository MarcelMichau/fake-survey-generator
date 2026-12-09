using Microsoft.EntityFrameworkCore.Migrations;

namespace FakeSurveyGenerator.Modularity.Persistence;

public static class AppRuntimeRole
{
    public const string Name = "app_runtime";

    public const string AuditRetention = "audit_retention";

    public const string AuditErase = "audit_erase";

    public static void GrantRuntimeAccess(this MigrationBuilder migrationBuilder, string schema)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        migrationBuilder.Sql($"IF DATABASE_PRINCIPAL_ID(N'{Name}') IS NULL CREATE ROLE [{Name}];");
        migrationBuilder.Sql($"GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::{QuoteIdentifier(schema)} TO [{Name}];");
    }

    public static void RevokeRuntimeAccess(this MigrationBuilder migrationBuilder, string schema)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        migrationBuilder.Sql($"REVOKE SELECT, INSERT, UPDATE, DELETE ON SCHEMA::{QuoteIdentifier(schema)} FROM [{Name}];");
    }

    public static void MakeAuditEntriesInsertOnly(this MigrationBuilder migrationBuilder, string schema)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        var table = $"{QuoteIdentifier(schema)}.[AuditEntries]";
        migrationBuilder.Sql($"DENY UPDATE, DELETE ON {table} TO [{Name}];");
        migrationBuilder.Sql($"IF DATABASE_PRINCIPAL_ID(N'{AuditRetention}') IS NULL CREATE ROLE [{AuditRetention}];");
        migrationBuilder.Sql($"GRANT SELECT, DELETE ON {table} TO [{AuditRetention}];");
        migrationBuilder.Sql($"IF DATABASE_PRINCIPAL_ID(N'{AuditErase}') IS NULL CREATE ROLE [{AuditErase}];");
        migrationBuilder.Sql($"GRANT SELECT ([Id], [ActorId], [OnBehalfOfId]), UPDATE ([ActorId], [OnBehalfOfId]) ON {table} TO [{AuditErase}];");
    }

    public static void RevokeAuditEntriesRestriction(this MigrationBuilder migrationBuilder, string schema)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        var table = $"{QuoteIdentifier(schema)}.[AuditEntries]";
        migrationBuilder.Sql($"REVOKE UPDATE, DELETE ON {table} FROM [{Name}];");
        migrationBuilder.Sql($"IF DATABASE_PRINCIPAL_ID(N'{AuditRetention}') IS NOT NULL REVOKE SELECT, DELETE ON {table} FROM [{AuditRetention}];");
        migrationBuilder.Sql($"IF DATABASE_PRINCIPAL_ID(N'{AuditErase}') IS NOT NULL REVOKE SELECT ([Id], [ActorId], [OnBehalfOfId]), UPDATE ([ActorId], [OnBehalfOfId]) ON {table} FROM [{AuditErase}];");
    }

    private static string QuoteIdentifier(string name) => $"[{name.Replace("]", "]]", StringComparison.Ordinal)}]";
}
