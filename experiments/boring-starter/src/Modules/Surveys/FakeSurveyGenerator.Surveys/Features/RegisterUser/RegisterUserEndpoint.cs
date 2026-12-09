using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modularity.Idempotency;
using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Contracts;

namespace FakeSurveyGenerator.Surveys.Features.RegisterUser;

internal static class RegisterUserEndpoint
{
    public static void Map(IEndpointRouteBuilder module) =>
        module.MapPost("/registration", async Task<IResult> (ClaimsPrincipal caller, RegisterUserHandler handler, HttpContext http, CancellationToken ct) =>
                await handler.HandleAsync(ProfileFrom(caller), ct) switch
                {
                    Registration { IsNewRegistration: true } registration =>
                        TypedResults.Created($"{http.Request.PathBase}{http.Request.Path}", registration.User),
                    Registration registration => TypedResults.Ok(registration.User),
                    RuleBrokenError e => e.ToProblem(),
                    ForbiddenError e => e.ToProblem(),
                })
            .WithName("RegisterSurveyUser")
            .WithSummary("Register the signed-in user from their token's name and email claims")
            .RequirePermission(SurveysPermissions.Write)
            .RequireIdempotencyKey()
            .Produces<UserResponse>(StatusCodes.Status201Created)
            .Produces<UserResponse>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

    private static RegistrationProfile ProfileFrom(ClaimsPrincipal caller) =>
        new(caller.FindFirst("name")?.Value, (caller.FindFirst("email") ?? caller.FindFirst(ClaimTypes.Email))?.Value);
}
