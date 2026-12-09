namespace FakeSurveyGenerator.SharedKernel;

public interface IIntegrationEvent
{
    static abstract string Subject { get; }

    string OrderingKey { get; }
}
