using System.Text.Json;
using System.Text.Json.Serialization;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Surveys.Domain;
using FakeSurveyGenerator.Surveys.Features.CreateSurvey;

namespace FakeSurveyGenerator.Surveys.Features;

internal sealed record UserResponse(int Id, string DisplayName, string EmailAddress, string ExternalUserId, DateTimeOffset CreatedOn)
{
    public static UserResponse From(User user) =>
        new(user.Id, user.DisplayName.Value, user.EmailAddress.Value, user.ExternalUserId.Value, user.CreatedOn);
}

internal sealed record SurveyOptionResponse(string OptionText, int NumberOfVotes, int PreferredNumberOfVotes);

internal sealed record SurveyResponse(
    int Id,
    string Topic,
    string RespondentType,
    int NumberOfRespondents,
    bool IsRigged,
    DateTimeOffset CreatedOn,
    IReadOnlyList<SurveyOptionResponse> Options)
{
    public static SurveyResponse From(Survey survey) => new(
        survey.Id,
        survey.Topic.Value,
        survey.RespondentType.Value,
        survey.NumberOfRespondents,
        survey.IsRigged,
        survey.CreatedOn,
        [.. survey.Options.Select(option => new SurveyOptionResponse(option.OptionText.Value, option.NumberOfVotes, option.PreferredNumberOfVotes))]);
}

internal sealed record VersionedSurvey(SurveyResponse Survey, string ETag)
{
    public static VersionedSurvey From(Survey survey) => new(SurveyResponse.From(survey), survey.ETag());
}

internal sealed record UserSurveyResponse(
    int Id,
    string Topic,
    string RespondentType,
    int NumberOfRespondents,
    int NumberOfOptions,
    string WinningOption,
    int WinningOptionNumberOfVotes,
    DateTimeOffset CreatedOn,
    string ETag)
{
    public static UserSurveyResponse From(Survey survey)
    {
        var winner = survey.Options.Select((option, index) => (option, index))
            .OrderByDescending(entry => entry.option.NumberOfVotes)
            .ThenBy(entry => entry.index)
            .First().option;
        return new(survey.Id, survey.Topic.Value, survey.RespondentType.Value, survey.NumberOfRespondents, survey.Options.Count,
            winner.OptionText.Value, winner.NumberOfVotes, survey.CreatedOn, survey.ETag());
    }
}

internal sealed record SurveyDeleted;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(UserResponse))]
[JsonSerializable(typeof(SurveyResponse))]
[JsonSerializable(typeof(UserSurveyResponse[]))]
[JsonSerializable(typeof(CreateSurveyRequest))]
internal sealed partial class SurveysJsonContext : JsonSerializerContext;
