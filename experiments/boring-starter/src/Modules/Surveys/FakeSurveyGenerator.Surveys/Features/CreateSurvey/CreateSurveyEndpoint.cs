using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modularity.Idempotency;
using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Contracts;

namespace FakeSurveyGenerator.Surveys.Features.CreateSurvey;

internal static class CreateSurveyEndpoint
{
    public static void Map(IEndpointRouteBuilder module) =>
        module.MapPost("/", async Task<IResult> (CreateSurveyRequest request, CreateSurveyHandler handler, HttpContext http, CancellationToken ct) =>
                await handler.HandleAsync(request, ct) switch
                {
                    VersionedSurvey created => TypedResults.Created($"{http.Request.PathBase}{http.Request.Path.Value!.TrimEnd('/')}/{created.Survey.Id}", created.Survey)
                        .WithETag(created.ETag),
                    RuleBrokenError e => e.ToProblem(),
                    ForbiddenError e => e.ToProblem(),
                })
            .WithName("CreateSurvey")
            .WithSummary("Create a survey and generate its votes")
            .RequirePermission(SurveysPermissions.Write, delegatedOnly: true)
            .RequireIdempotencyKey()
            .Produces<SurveyResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
}
