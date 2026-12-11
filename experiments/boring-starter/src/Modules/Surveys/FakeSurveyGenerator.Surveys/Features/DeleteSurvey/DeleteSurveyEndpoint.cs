using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Contracts;

namespace FakeSurveyGenerator.Surveys.Features.DeleteSurvey;

internal static class DeleteSurveyEndpoint
{
    public static void Map(IEndpointRouteBuilder module) =>
        module.MapDelete("/{id:int}", async Task<IResult> (int id, IfMatch? ifMatch, DeleteSurveyHandler handler, CancellationToken ct) =>
                await handler.HandleAsync(id, ifMatch!, ct) switch
                {
                    SurveyDeleted => TypedResults.NoContent(),
                    NotFoundError e => e.ToProblem(),
                    ForbiddenError e => e.ToProblem(),
                    PreconditionFailedError e => e.ToProblem(),
                })
            .WithName("DeleteSurvey")
            .WithSummary("Delete one of the signed-in user's surveys (requires If-Match)")
            .RequirePermission(SurveysPermissions.Write, delegatedOnly: true)
            .RequireIfMatch()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
}
