using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Contracts;

namespace FakeSurveyGenerator.Surveys.Features.GetSurvey;

internal static class GetSurveyEndpoint
{
    public static void Map(IEndpointRouteBuilder module) =>
        module.MapGet("/{id:int}", async Task<IResult> (int id, GetSurveyHandler handler, CancellationToken ct) =>
                await handler.HandleAsync(id, ct) switch
                {
                    VersionedSurvey found => TypedResults.Ok(found.Survey).WithETag(found.ETag),
                    NotFoundError e => e.ToProblem(),
                    ForbiddenError e => e.ToProblem(),
                })
            .WithName("GetSurvey")
            .WithSummary("Get one of the signed-in user's surveys (returns its ETag)")
            .RequirePermission(SurveysPermissions.Read, delegatedOnly: true)
            .Produces<SurveyResponse>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
}
