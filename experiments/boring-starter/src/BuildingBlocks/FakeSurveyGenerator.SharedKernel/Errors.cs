namespace FakeSurveyGenerator.SharedKernel;


public sealed record NotFoundError(string Resource, string Id);

public sealed record UnavailableError(string Code, string Detail, TimeSpan? RetryAfter = null);

public sealed record ConflictError(string Code, string Detail);

public sealed record RuleBrokenError(string Code, string Detail);

public sealed record ForbiddenError(string Code, string Detail);

/// <summary>The If-Match ETag is stale (412).</summary>
/// <param name="Resource">Resource kind.</param>
/// <param name="Id">The identifier of the resource.</param>
public sealed record PreconditionFailedError(string Resource, string Id);
