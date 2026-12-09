using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Surveys.Contracts.IntegrationEvents;

public sealed record SurveyCreatedV1(int SurveyId, int NumberOfRespondents, int NumberOfOptions, DateTimeOffset CreatedOn) : IIntegrationEvent
{
    public static string Subject => "surveys.survey-created.v1";

    public string OrderingKey => SurveyId.ToString(CultureInfo.InvariantCulture);
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(SurveyCreatedV1))]
public sealed partial class SurveysIntegrationEventsJsonContext : JsonSerializerContext;
