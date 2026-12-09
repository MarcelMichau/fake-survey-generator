using System.Data;
using Microsoft.Data.SqlClient;
using OpenTelemetry;

namespace FakeSurveyGenerator.Messaging;

public sealed class OutboxLock : IAsyncDisposable
{
    private readonly SqlConnection _connection;
    private readonly string _resource;

    private OutboxLock(SqlConnection connection, string resource)
    {
        _connection = connection;
        _resource = resource;
    }

    public static string ResourceFor(string module) => $"outbox-relay:{module}";

    public static async Task<OutboxLock?> TryAcquireAsync(string connectionString, string module, TimeSpan wait, CancellationToken cancellationToken)
    {
        using var untraced = SuppressInstrumentationScope.Begin();
        var settings = new SqlConnectionStringBuilder(connectionString) { Pooling = false, ConnectRetryCount = 0 };
        var connection = new SqlConnection(settings.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = new SqlCommand("sp_getapplock", connection);
            command.CommandType = CommandType.StoredProcedure;
            command.CommandTimeout = (int)wait.TotalSeconds + 30;
            command.Parameters.AddWithValue("@Resource", ResourceFor(module));
            command.Parameters.AddWithValue("@LockMode", "Exclusive");
            command.Parameters.AddWithValue("@LockOwner", "Session");
            command.Parameters.AddWithValue("@LockTimeout", (int)wait.TotalMilliseconds);
            var result = command.Parameters.Add("@Result", SqlDbType.Int);
            result.Direction = ParameterDirection.ReturnValue;
            await command.ExecuteNonQueryAsync(cancellationToken);

            if ((int)result.Value >= 0)
            {
                return new OutboxLock(connection, ResourceFor(module));
            }
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }

        await connection.DisposeAsync();
        return null;
    }

    public async Task<bool> IsHeldAsync(CancellationToken cancellationToken)
    {
        using var untraced = SuppressInstrumentationScope.Begin();
        try
        {
            await using var command = new SqlCommand("SELECT APPLOCK_MODE('public', @Resource, 'Session')", _connection);
            command.Parameters.AddWithValue("@Resource", _resource);
            return (string?)await command.ExecuteScalarAsync(cancellationToken) == "Exclusive";
        }
        catch (SqlException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
