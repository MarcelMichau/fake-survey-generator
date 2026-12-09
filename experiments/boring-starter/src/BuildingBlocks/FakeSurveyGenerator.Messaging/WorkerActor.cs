using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Messaging;

public static class WorkerActor
{
    public static Actor OnBehalfOf(IServiceProvider services, string? initiatedBy)
    {
        ArgumentNullException.ThrowIfNull(services);
        var configured = services.GetService<IOptions<MessagingOptions>>()?.Value.ActorId;
        var id = string.IsNullOrWhiteSpace(configured) ? services.GetRequiredService<IHostEnvironment>().ApplicationName : configured;
        return new Actor(id, ActorType.Service, OnBehalfOfId: initiatedBy);
    }
}
