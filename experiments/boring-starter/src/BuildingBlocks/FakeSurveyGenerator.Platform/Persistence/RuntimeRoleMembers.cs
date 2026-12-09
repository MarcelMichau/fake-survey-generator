using System.ComponentModel.DataAnnotations;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using FakeSurveyGenerator.Modularity.Persistence;

namespace FakeSurveyGenerator.Platform.Persistence;

public static class RuntimeRoleMembers
{
    private static readonly HashSet<string> s_roles =
    [
        with(StringComparer.Ordinal),
        AppRuntimeRole.Name,
        AppRuntimeRole.AuditRetention,
        AppRuntimeRole.AuditErase,
    ];

    public static async Task EnsureMembersAsync(SqlConnection connection, IEnumerable<AppPrincipal> principals, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(principals);

        foreach (var principal in principals)
        {
            if (!s_roles.Contains(principal.Role))
            {
                throw new InvalidOperationException($"'{principal.Role}' is not a runtime role ({string.Join(", ", s_roles)}).");
            }

            var others = string.Join(Environment.NewLine, s_roles.Where(role => role != principal.Role).Select(role => $"""
                IF ISNULL(IS_ROLEMEMBER(N'{role}', @name), 0) = 1
                BEGIN
                    SET @statement = N'ALTER ROLE [{role}] DROP MEMBER ' + QUOTENAME(@name);
                    EXEC (@statement);
                END
                """));
            await using var command = new SqlCommand(
                $"""
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                DECLARE @statement NVARCHAR(MAX);
                IF @clientId IS NOT NULL
                BEGIN
                    DECLARE @sid VARBINARY(16) = CONVERT(VARBINARY(16), CONVERT(UNIQUEIDENTIFIER, @clientId));
                    IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = @name AND type = 'E' AND sid <> @sid)
                    BEGIN
                        SET @statement = N'DROP USER ' + QUOTENAME(@name);
                        EXEC (@statement);
                    END
                    IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = @name AND type <> 'E')
                    BEGIN
                        THROW 50001, 'The runtime identity name belongs to a non-Entra database principal.', 1;
                    END
                    IF DATABASE_PRINCIPAL_ID(@name) IS NULL
                    BEGIN
                        SET @statement = N'CREATE USER ' + QUOTENAME(@name) + N' WITH SID = ' + CONVERT(NVARCHAR(40), @sid, 1) + N', TYPE = E';
                        EXEC (@statement);
                    END
                END
                IF IS_ROLEMEMBER(N'db_owner', @name) = 1
                BEGIN
                    SET @statement = N'ALTER ROLE [db_owner] DROP MEMBER ' + QUOTENAME(@name);
                    EXEC (@statement);
                END
                {others}
                IF DATABASE_PRINCIPAL_ID(N'{principal.Role}') IS NULL
                BEGIN
                    SET @statement = N'CREATE ROLE [{principal.Role}]';
                    EXEC (@statement);
                END
                IF ISNULL(IS_ROLEMEMBER(N'{principal.Role}', @name), 0) = 0
                BEGIN
                    SET @statement = N'ALTER ROLE [{principal.Role}] ADD MEMBER ' + QUOTENAME(@name);
                    EXEC (@statement);
                END
                COMMIT TRANSACTION;
                """,
                connection);
            command.Parameters.AddWithValue("@name", principal.Name);
            command.Parameters.AddWithValue("@clientId", (object?)principal.ClientId ?? DBNull.Value);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}

public sealed class AppPrincipal
{
    [Required]
    public string Name { get; set; } = "";

    public string? ClientId { get; set; }

    public string Role { get; set; } = AppRuntimeRole.Name;
}

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    [ValidateEnumeratedItems]
    public List<AppPrincipal> AppPrincipals { get; set; } = [];
}

[OptionsValidator]
internal sealed partial class DatabaseOptionsValidator : IValidateOptions<DatabaseOptions>;
