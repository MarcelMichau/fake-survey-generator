using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Modularity;

public static class ETags
{
    public static string From(byte[] rowVersion) => $"\"{Convert.ToBase64String(rowVersion)}\"";

    public static string ETag(this AggregateRoot aggregate)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        return From(aggregate.RowVersion);
    }

    public static IResult WithETag(this IResult result, string etag) => new ETagResult(result, etag);

    private sealed class ETagResult(IResult inner, string etag) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.ETag = etag;
            return inner.ExecuteAsync(httpContext);
        }
    }
}

public sealed record IfMatch(string Value)
{
    public const string HeaderName = "If-Match";

    public byte[]? RowVersion
    {
        get
        {
            var value = Value.Trim();
            if (value.Length < 2 || value[0] != '"' || value[^1] != '"')
            {
                return null;
            }

            var buffer = new byte[value.Length];
            return Convert.TryFromBase64String(value[1..^1], buffer, out var written) ? buffer[..written] : null;
        }
    }

    public static ValueTask<IfMatch?> BindAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var header = context.Request.Headers.IfMatch.ToString();
        return ValueTask.FromResult(string.IsNullOrWhiteSpace(header) ? null : new IfMatch(header));
    }

    public bool Matches(AggregateRoot aggregate)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        return RowVersion is { } version && version.AsSpan().SequenceEqual(aggregate.RowVersion);
    }
}

public sealed record RequiresIfMatch;

public static class ConcurrencyEndpoints
{
    public static TBuilder RequireIfMatch<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(new RequiresIfMatch());
        builder.AddEndpointFilter(async (context, next) =>
            string.IsNullOrWhiteSpace(context.HttpContext.Request.Headers.IfMatch)
                ? ProblemMappings.Problem(
                    StatusCodes.Status428PreconditionRequired,
                    "Precondition required",
                    "Send the resource's current ETag in the If-Match header.",
                    "concurrency.if-match-required")
                : await next(context));
        builder.WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status428PreconditionRequired, typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), ["application/problem+json"]));
        builder.WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status412PreconditionFailed, typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), ["application/problem+json"]));
        return builder;
    }

    public static void UseExpectedVersion(this DbContext db, AggregateRoot aggregate, IfMatch ifMatch)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(ifMatch);
        db.Entry(aggregate).Property(a => a.RowVersion).OriginalValue = ifMatch.RowVersion ?? [];
    }

    public static async Task<PreconditionFailedError?> TrySaveChangesAsync(this DbContext db, string resource, string id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return new PreconditionFailedError(resource, id);
        }
    }
}
