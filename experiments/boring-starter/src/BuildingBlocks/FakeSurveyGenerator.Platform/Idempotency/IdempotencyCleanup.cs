using Microsoft.Data.SqlClient;

namespace FakeSurveyGenerator.Platform.Idempotency;

public static class IdempotencyCleanup
{
    public static async Task<long> DeleteExpiredAsync(SqlConnection connection, DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        long total = 0;
        while (true)
        {
            await using var command = new SqlCommand(
                $"DELETE TOP (@batch) FROM [{PlatformDbContext.Schema}].[IdempotencyRecords] WHERE [ExpiresAt] < @now;", connection);
            command.Parameters.AddWithValue("@batch", batchSize);
            command.Parameters.AddWithValue("@now", now);
            var rows = await command.ExecuteNonQueryAsync(cancellationToken);
            total += rows;
            if (rows < batchSize)
            {
                return total;
            }
        }
    }
}
