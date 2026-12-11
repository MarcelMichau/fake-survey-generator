using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modularity;

namespace FakeSurveyGenerator.Modules;

public static class ModuleCatalog
{
    public static IReadOnlyList<IModule> All { get; } =
    [
        new FakeSurveyGenerator.Surveys.SurveysModule(),
    ];

    private static readonly Lazy<IntegrationEventRegistry> s_messaging = new(() => new([.. All.Select(module => module.Messaging)]));

    public static IntegrationEventRegistry Messaging => s_messaging.Value;

    public static IReadOnlyList<string> Permissions => [.. All.SelectMany(module => module.Permissions)];

    public static IReadOnlyList<string> UserRoles => [.. All.SelectMany(module => module.UserRoles)];
}
