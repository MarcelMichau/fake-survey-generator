using CSharpFunctionalExtensions;
using FakeSurveyGenerator.Application.Abstractions;
using FakeSurveyGenerator.Application.Features.Surveys;
using FakeSurveyGenerator.Application.Shared.Errors;
using Microsoft.AspNetCore.Http.HttpResults;
using System.ComponentModel;
using FakeSurveyGenerator.Api.Filters;
using FakeSurveyGenerator.Api.Shared;

namespace FakeSurveyGenerator.Api.Surveys;

internal static class SurveyEndpoints
{
    extension(IEndpointRouteBuilder app)
    {
        internal void MapSurveyEndpoints()
        {
            var surveyGroup = app.MapGroup("/api/survey")
                .RequireAuthorization()
                .AddEndpointFilter<RequestLoggingEndpointFilter>()
                .AddEndpointFilter<ValidationLoggingEndpointFilter>();

            surveyGroup.MapGet("/{id:int}", GetSurvey)
                .WithName(nameof(GetSurvey))
                .WithSummary("Retrieves a specific Survey")
                .ProducesProblem(StatusCodes.Status404NotFound);

            surveyGroup.MapGet("/user", GetUserSurveys)
                .WithName(nameof(GetUserSurveys))
                .WithSummary("Retrieves all Surveys created by the current user");

            surveyGroup.MapPost("", CreateSurvey)
                .WithName(nameof(CreateSurvey))
                .WithSummary("Creates a new Survey");

            surveyGroup.MapPost("/analyze", AnalyzeSurvey)
                .WithName(nameof(AnalyzeSurvey))
                .WithSummary("Analyzes a Survey before creation")
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

            surveyGroup.MapDelete("/{id:int}", DeleteSurvey)
                .WithName(nameof(DeleteSurvey))
                .WithSummary("Deletes a Survey owned by the current user")
                .ProducesProblem(StatusCodes.Status404NotFound);
        }
    }

    private static async Task<Results<Ok<SurveyModel>, ProblemHttpResult>> GetSurvey(
        IQueryHandler<GetSurveyDetailQuery, Result<SurveyModel, Error>> handler,
        [Description("Primary key of the Survey")]
        int id,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await handler.Handle(new GetSurveyDetailQuery(id), cancellationToken);

        return FromResultWithValidationLogging(httpContext, result);
    }

    private static async Task<Results<Ok<List<UserSurveyModel>>, ProblemHttpResult>> GetUserSurveys(
        IQueryHandler<GetUserSurveysQuery, Result<List<UserSurveyModel>, Error>> handler,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await handler.Handle(new GetUserSurveysQuery(), cancellationToken);

        return FromResultWithValidationLogging(httpContext, result);
    }

    private static async
        Task<Results<CreatedAtRoute<SurveyModel>,
            UnprocessableEntity<IDictionary<string, string[]>>, ProblemHttpResult>> CreateSurvey(
            ICommandHandler<CreateSurveyCommand, Result<SurveyModel, Error>> handler,
            CreateSurveyCommand command,
            HttpContext httpContext,
            CancellationToken cancellationToken)
    {
        var result = await handler.Handle(command, cancellationToken);

        if (result.IsSuccess)
            return TypedResults.CreatedAtRoute(result.Value, nameof(GetSurvey), new { id = result.Value.Id });

        if (result.Error is ValidationError validationError)
        {
            httpContext.Items[ValidationLoggingEndpointFilter.ValidationErrorsKey] = validationError.Errors;
            return TypedResults.UnprocessableEntity(validationError.Errors);
        }

        if (MapErrorToStatusCode(result.Error) == StatusCodes.Status403Forbidden)
            return TypedResults.Problem($"Error Code: {result.Error.Code}. Error Message: {result.Error.Message}",
                statusCode: StatusCodes.Status403Forbidden);

        return TypedResults.UnprocessableEntity(
            (IDictionary<string, string[]>)new Dictionary<string, string[]>
            {
                [result.Error.Code] = [result.Error.Message]
            });
    }

    private static async Task<Results<Ok<SurveyAnalysisModel>,
        UnprocessableEntity<IDictionary<string, string[]>>, ProblemHttpResult>> AnalyzeSurvey(
        ICommandHandler<AnalyzeSurveyCommand, Result<SurveyAnalysisModel, Error>> handler,
        AnalyzeSurveyCommand command,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await handler.Handle(command, cancellationToken);

        if (result.IsSuccess)
        {
            return TypedResults.Ok(result.Value);
        }

        if (result.Error is ValidationError validationError)
        {
            httpContext.Items[ValidationLoggingEndpointFilter.ValidationErrorsKey] = validationError.Errors;
            return TypedResults.UnprocessableEntity(validationError.Errors);
        }

        var statusCode = result.Error.Code.StartsWith("survey-analysis.", StringComparison.Ordinal)
            ? StatusCodes.Status503ServiceUnavailable
            : StatusCodes.Status400BadRequest;

        return TypedResults.Problem(
            $"Error Code: {result.Error.Code}. Error Message: {result.Error.Message}",
            statusCode: statusCode);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteSurvey(
        ICommandHandler<DeleteSurveyCommand, Result<int, Error>> handler,
        [Description("Primary key of the Survey")]
        int id,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await handler.Handle(new DeleteSurveyCommand(id), cancellationToken);

        if (result.IsSuccess)
            return TypedResults.NoContent();

        if (result.Error is ValidationError validationError)
        {
            httpContext.Items[ValidationLoggingEndpointFilter.ValidationErrorsKey] = validationError.Errors;
        }

        return TypedResults.Problem($"Error Code: {result.Error.Code}. Error Message: {result.Error.Message}",
            statusCode: MapErrorToStatusCode(result.Error));
    }

    private static Results<Ok<T>, ProblemHttpResult> FromResultWithValidationLogging<T>(
        HttpContext httpContext,
        Result<T, Error> result)
    {
        if (result.IsSuccess)
        {
            return TypedResults.Ok(result.Value);
        }

        if (result.Error is ValidationError validationError)
        {
            httpContext.Items[ValidationLoggingEndpointFilter.ValidationErrorsKey] = validationError.Errors;
        }

        return TypedResults.Problem($"Error Code: {result.Error.Code}. Error Message: {result.Error.Message}",
            statusCode: MapErrorToStatusCode(result.Error));
    }

    private static int MapErrorToStatusCode(Error error)
    {
        return ApiResultExtensions.MapErrorToStatusCode(error);
    }
}
