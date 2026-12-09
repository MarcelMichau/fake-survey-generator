using System.Text.Json.Nodes;
using Aspire.Hosting.Azure;
using FakeSurveyGenerator.Messaging;
using Provisioning = Azure.Provisioning.ServiceBus;

namespace FakeSurveyGenerator.AppHost.Infrastructure;

internal static class Messaging
{
    private const string ServiceBusName = "messaging";

    public static IResourceBuilder<AzureServiceBusResource> AddMessaging(
        this IDistributedApplicationBuilder builder, EnvironmentProfile profile, Network? network, IntegrationEventRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(registry);

        var bus = builder.AddAzureServiceBus(ServiceBusName);
        var subscriptions = registry.Modules.SelectMany(module => module.Subscriptions).ToList();

        var topics = new Dictionary<string, IResourceBuilder<AzureServiceBusTopicResource>>(StringComparer.Ordinal);
        foreach (var module in registry.Modules)
        {
            topics[module.Topic] = bus.AddServiceBusTopic(TopicResourceName(module.Topic), module.Topic)
                .WithProperties(topic =>
                {
                    topic.RequiresDuplicateDetection = true;
                    topic.DuplicateDetectionHistoryTimeWindow = TimeSpan.FromMinutes(10);
                });
        }

        foreach (var subscription in subscriptions)
        {
            topics[subscription.Topic].AddServiceBusSubscription(SubscriptionResourceName(subscription), subscription.Name)
                .WithProperties(resource =>
                {
                    resource.MaxDeliveryCount = 10;
                    resource.LockDuration = TimeSpan.FromMinutes(1);
                    resource.RequiresSession = subscription.Ordered;
                });
        }

        bus.ConfigureInfrastructure(infra =>
        {
            infra.GetProvisionableResources().OfType<Provisioning.ServiceBusNamespace>().Single().MinimumTlsVersion =
                Provisioning.ServiceBusMinimumTlsVersion.Tls1_2;

            var provisioned = infra.GetProvisionableResources().OfType<Provisioning.ServiceBusSubscription>().ToList();
            foreach (var subscription in subscriptions)
            {
                var identifier = Azure.Provisioning.Infrastructure.NormalizeBicepIdentifier(SubscriptionResourceName(subscription));
                var parent = provisioned.Single(resource => resource.BicepIdentifier == identifier);
                parent.DeadLetteringOnFilterEvaluationExceptions = true;   // not in Aspire's subscription model
                var rule = new Provisioning.ServiceBusRule($"{identifier}_filter")
                {
                    Parent = parent,
                    Name = SubscriptionFilterRule,
                    FilterType = Provisioning.ServiceBusFilterType.SqlFilter,
                    SqlFilter = { SqlExpression = subscription.SqlFilter },
                };
                infra.Add(rule);
            }
        });

        bus.RunAsEmulator(emulator => emulator.WithSqlServer(sql => sql.WithAzureSqlDatabaseImage()).WithConfiguration(config =>
        {
            foreach (var topic in config["UserConfig"]!["Namespaces"]![0]!["Topics"]?.AsArray() ?? [])
            {
                topic!["Properties"]!["DuplicateDetectionHistoryTimeWindow"] = "PT5M";

                if (topic["Subscriptions"] is not JsonArray { Count: > 0 })
                {
                    topic["Subscriptions"] = new JsonArray(new JsonObject
                    {
                        ["Name"] = NoSubscribers,
                        ["Properties"] = new JsonObject
                        {
                            ["DeadLetteringOnMessageExpiration"] = false,
                            ["DefaultMessageTimeToLive"] = "PT1H",
                            ["LockDuration"] = "PT1M",
                            ["MaxDeliveryCount"] = 1,
                            ["ForwardDeadLetteredMessagesTo"] = "",
                            ["ForwardTo"] = "",
                            ["RequiresSession"] = false,
                        },
                        ["Rules"] = new JsonArray(new JsonObject
                        {
                            ["Name"] = SubscriptionFilterRule,
                            ["Properties"] = new JsonObject
                            {
                                ["FilterType"] = "Sql",
                                ["SqlFilter"] = new JsonObject { ["SqlExpression"] = "1=0" },
                            },
                        }),
                    });
                    continue;
                }

                foreach (var node in topic["Subscriptions"]?.AsArray() ?? [])
                {
                    var subscription = subscriptions.Single(s =>
                        s.Topic == topic["Name"]!.GetValue<string>() && s.Name == node!["Name"]!.GetValue<string>());
                    node!["Rules"] = new JsonArray(new JsonObject
                    {
                        ["Name"] = SubscriptionFilterRule,
                        ["Properties"] = new JsonObject
                        {
                            ["FilterType"] = "Sql",
                            ["SqlFilter"] = new JsonObject { ["SqlExpression"] = subscription.SqlFilter },
                        },
                    });
                }
            }
        }));

        if (network is not null && profile.ServiceBusPrivate)
        {
            network.PrivateEndpoints.AddPrivateEndpoint(bus);
        }

        return bus;
    }

    private const string NoSubscribers = "no-subscribers";
    private const string SubscriptionFilterRule = "subscription-filter";

    private static string TopicResourceName(string topic) => $"{topic}-topic";

    private static string SubscriptionResourceName(SubscriptionDescription subscription) => $"{subscription.Topic}-{subscription.Name}-sub";
}
