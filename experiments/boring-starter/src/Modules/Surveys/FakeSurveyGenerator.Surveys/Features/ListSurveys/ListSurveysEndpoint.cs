using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Contracts;

namespace FakeSurveyGenerator.Surveys.Features.ListSurveys;

internal static class ListSurveysEndpoint
{
    public static void Map(IEndpointRouteBuilder module) =>
        module.MapGet("/", async Task<IResult> (ListSurveysHandler handler, CancellationToken ct) =>
                await handler.HandleAsync(ct) switch
                {
                    UserSurveyResponse[] surveys => TypedResults.Ok(surveys),
                    ForbiddenError e => e.ToProblem(),
                })
            .WithName("ListSurveys")
            .WithSummary("List the signed-in user's surveys, newest first, with each survey's ETag")
            .RequirePermission(SurveysPermissions.Read, delegatedOnly: true)
            .Produces<UserSurveyResponse[]>()
            .ProducesProblem(StatusCodes.Status403Forbidden);
}
