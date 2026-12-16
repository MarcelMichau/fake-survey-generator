namespace FakeSurveyGenerator.SharedKernel;

public sealed record NotFoundError(string Resource, string Id);

public sealed record UnavailableError(string Code, string Detail, TimeSpan? RetryAfter = null);

public sealed record ConflictError(string Code, string Detail);

public sealed record RuleBrokenError(string Code, string Detail);

public sealed record ForbiddenError(string Code, string Detail);

public sealed record PreconditionFailedError(string Resource, string Id);
