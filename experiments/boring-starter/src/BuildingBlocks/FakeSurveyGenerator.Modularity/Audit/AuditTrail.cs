using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using FakeSurveyGenerator.Modularity.Persistence;

namespace FakeSurveyGenerator.Modularity.Audit;

public static class AuditTrail
{
    public static System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver JsonTypeInfoResolver => AuditJsonContext.Default;

    public const int DefaultLimit = 50;
    public const int MaxLimit = 100;

    public static bool TryReadPaging(int? limit, string? cursor, [NotNullWhen(true)] out AuditPaging? paging, [NotNullWhen(false)] out IResult? problem)
    {
        var size = limit ?? DefaultLimit;
        AuditCursor? after = null;
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (size is < 1 or > MaxLimit)
        {
            errors["limit"] = [$"limit must be between 1 and {MaxLimit}."];
        }

        if (cursor is not null && !AuditCursor.TryDecode(cursor, out after))
        {
            errors["cursor"] = ["The cursor is not one this API returned."];
        }

        if (errors.Count > 0)
        {
            paging = null;
            problem = TypedResults.ValidationProblem(errors);
            return false;
        }

        paging = new AuditPaging(size, after);
        problem = null;
        return true;
    }

    public static async Task<AuditPage> ReadPageAsync(IQueryable<AuditEntry> entries, AuditPaging paging, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(paging);
        var query = entries.AsNoTracking();
        if (paging.After is { } after)
        {
            query = query.Where(entry => entry.OccurredAt < after.OccurredAt || (entry.OccurredAt == after.OccurredAt && entry.Id.CompareTo(after.Id) < 0));
        }

        var rows = await query.OrderByDescending(entry => entry.OccurredAt).ThenByDescending(entry => entry.Id)
            .Take(paging.Limit + 1)
            .ToListAsync(cancellationToken);

        var page = rows.Take(paging.Limit).ToList();
        var next = rows.Count > paging.Limit ? new AuditCursor(page[^1].OccurredAt, page[^1].Id).Encode() : null;
        return new AuditPage(
            [.. page.Select(entry => new AuditEntryResponse(
                entry.Id, entry.OccurredAt, entry.Action, entry.EntityType, entry.EntityId, entry.ActorId, entry.ActorType,
                entry.ClientAppId, entry.OnBehalfOfId, JsonElement.Parse(entry.Changes), entry.Reason, entry.TraceId))],
            next);
    }
}

public sealed record AuditPaging(int Limit, AuditCursor? After);

public sealed record AuditPage(IReadOnlyList<AuditEntryResponse> Items, string? NextCursor);

public sealed record AuditEntryResponse(
    Guid Id,
    DateTimeOffset OccurredAt,
    string Action,
    string EntityType,
    string EntityId,
    string ActorId,
    string ActorType,
    string? ClientAppId,
    string? OnBehalfOfId,
    JsonElement Changes,
    string? Reason,
    string? TraceId);

public sealed record AuditCursor(DateTimeOffset OccurredAt, Guid Id)
{
    public string Encode() =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes($"{OccurredAt.UtcTicks.ToString(CultureInfo.InvariantCulture)}|{Id}"));

    public static bool TryDecode(string value, [NotNullWhen(true)] out AuditCursor? cursor)
    {
        ArgumentNullException.ThrowIfNull(value);
        cursor = null;
        try
        {
            var parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(value)).Split('|');
            if (parts.Length == 2
                && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                && Guid.TryParse(parts[1], out var id))
            {
                cursor = new AuditCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
            }
        }
        catch (FormatException)
        {
        }

        return cursor is not null;
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(AuditPage))]
internal sealed partial class AuditJsonContext : JsonSerializerContext;
