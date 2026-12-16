using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Modularity;

public static class ProblemMappings
{
    public static ProblemHttpResult ToProblem(this NotFoundError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return Problem(StatusCodes.Status404NotFound, "Not found", $"{error.Resource} '{error.Id}' was not found.", $"{error.Resource}.not-found");
    }

    public static ProblemHttpResult ToProblem(this UnavailableError error, HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(response);
        if (error.RetryAfter is { } delay && delay > TimeSpan.Zero)
        {
            response.Headers.RetryAfter = Math.Ceiling(delay.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return Problem(StatusCodes.Status503ServiceUnavailable, "Service unavailable", error.Detail, error.Code);
    }

    public static ProblemHttpResult ToProblem(this ConflictError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return Problem(StatusCodes.Status409Conflict, "Conflict", error.Detail, error.Code);
    }

    public static ProblemHttpResult ToProblem(this RuleBrokenError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return Problem(StatusCodes.Status422UnprocessableEntity, "Rule broken", error.Detail, error.Code);
    }

    public static ProblemHttpResult ToProblem(this ForbiddenError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return Problem(StatusCodes.Status403Forbidden, "Forbidden", error.Detail, error.Code);
    }

    public static ProblemHttpResult ToProblem(this PreconditionFailedError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return Problem(StatusCodes.Status412PreconditionFailed, "Precondition failed",
            $"{error.Resource} '{error.Id}' has changed since it was read. Fetch it again and retry with the new ETag.",
            $"{error.Resource}.precondition-failed");
    }

    internal static ProblemHttpResult Problem(int status, string title, string detail, string code) =>
        TypedResults.Problem(statusCode: status, title: title, detail: detail,
            extensions: new Dictionary<string, object?> { ["code"] = code });
}
