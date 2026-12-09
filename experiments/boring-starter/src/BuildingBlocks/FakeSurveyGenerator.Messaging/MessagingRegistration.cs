using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FakeSurveyGenerator.Messaging;

public static class MessagingRegistration
{
    public static IServiceCollection AddOutboxMessaging(this IServiceCollection services, IntegrationEventRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(registry);
        services.AddSingleton(registry);
        services.TryAddSingleton(TimeProvider.System);
        if (registry.Modules.Any(module => module.Publications.Count > 0))
        {
            services.TryAddScoped<Outbox>();
        }

        return services;
    }

    public static IServiceCollection AddIntegrationEventDispatch(this IServiceCollection services, IntegrationEventRegistry registry)
    {
        services.AddOutboxMessaging(registry);
        AddMessagingOptions(services);
        services.TryAddSingleton<IntegrationEventDispatcher>();
        foreach (var consumer in registry.Modules.SelectMany(module => module.Subscriptions).SelectMany(subscription => subscription.Consumers))
        {
            consumer.Register(services);
        }

        return services;
    }

    public static IHostApplicationBuilder AddServiceBusMessaging(
        this IHostApplicationBuilder builder, IntegrationEventRegistry registry, string connectionName = "messaging")
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddAzureServiceBusClient(connectionName);
        builder.Services.AddIntegrationEventDispatch(registry);
        builder.Services.AddHostedService<SubscriptionProcessors>();
        return builder;
    }

    public static IServiceCollection AddOutboxRelay<TDbContext>(this IServiceCollection services, MessagingDescription description)
        where TDbContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(description);

        services.AddSingleton<IHostedService>(provider => new OutboxRelay<TDbContext>(
            module: description.Topic,
            topic: description.Topic,
            provider.GetRequiredService<Azure.Messaging.ServiceBus.ServiceBusClient>(),
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<IOptions<MessagingOptions>>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<OutboxRelay<TDbContext>>>()));
        return services;
    }

    private static void AddMessagingOptions(IServiceCollection services)
    {
        services.AddOptions<MessagingOptions>().BindConfiguration(MessagingOptions.SectionName).ValidateOnStart();
        services.TryAddSingleton<IValidateOptions<MessagingOptions>, MessagingOptionsValidator>();
    }
}
