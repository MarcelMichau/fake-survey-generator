using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modularity.Idempotency;
using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Contracts;

namespace FakeSurveyGenerator.Surveys.Features.AnalyzeSurvey;

internal static class AnalyzeSurveyEndpoint
{
    public static readonly TimeSpan Deadline = TimeSpan.FromSeconds(58);

    public static void Map(IEndpointRouteBuilder module) =>
        module.MapPost("/analysis", async Task<IResult> (AnalyzeSurveyRequest request, ISurveySemanticAnalyzer analyzer, RegisteredUsers users, CancellationToken ct) =>
                !users.IsUser
                    ? RegisteredUsers.UserRequired().ToProblem()
                    : await analyzer.AnalyzeAsync(request, ct) switch
                    {
                        SurveyAnalysisModel analysis => TypedResults.Ok(analysis),
                        AnalysisUnavailable e => TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Survey analysis unavailable",
                            detail: e.Detail, extensions: new Dictionary<string, object?> { ["code"] = e.Code }),
                    })
            .WithName("AnalyzeSurvey")
            .WithSummary("Analyse a draft survey's wording and options for warnings")
            .RequirePermission(SurveysPermissions.Write)
            .RequireIdempotencyKey()
            .Produces<SurveyAnalysisModel>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithRequestTimeout(Deadline);
}
