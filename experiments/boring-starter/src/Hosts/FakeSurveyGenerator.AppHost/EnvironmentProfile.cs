using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace FakeSurveyGenerator.AppHost;

internal sealed record EnvironmentProfile
{
    public required string Name { get; init; }

    public required bool IsAzure { get; init; }

    public required string AppEnvironment { get; init; }

    private int AddressOctet { get; init; }

    public bool InternalEnvironment { get; private init; }

    public bool ZoneRedundant { get; private init; }

    public bool ServiceBusPrivate { get; private init; }

    public bool AppConfigurationPublicAccess { get; private init; }

    public string AppConfigurationSku { get; private init; } = "standard";

    public bool DocsClient { get; private init; }

    public bool SqlServerless { get; private init; }

    public int SqlVCores { get; private init; } = 2;

    public bool KeyVaultPurgeProtection { get; private init; }

    public bool AppConfigurationPurgeProtection { get; private init; }

    public int ApiMinReplicas { get; private init; }

    public int ApiMaxReplicas { get; private init; } = 2;

    public int WorkerMinReplicas { get; private init; } = 1;

    public int WorkerMaxReplicas { get; private init; } = 2;

    public int LogRetentionDays { get; private init; } = 30;

    public double? LogDailyCapGb { get; private init; }

    public int IngestionAlertMb { get; private init; } = 5000;

    public string AlertEmails { get; private init; } = "";

    public string AlertWebhook { get; private init; } = "";

    /// <summary>
    /// Durable Task Scheduler capacity units (<c>Parameters__dts_capacity_units</c>): 0 = Consumption (the default in both
    /// environments, S11), 1-3 = Dedicated. Zone redundancy needs 3 and depends on the region.
    /// </summary>
    public int DtsCapacityUnits { get; private init; }

    public int MessagesPerReplica { get; private init; } = 10;

    public bool NatGateway { get; private init; }

    public string VnetAddressSpace => $"10.{AddressOctet}.0.0/16";

    public string Subnet(string thirdOctetAndPrefix) => $"10.{AddressOctet}.{thirdOctetAndPrefix}";

    private static readonly EnvironmentProfile s_local = new() { Name = "Local", IsAzure = false, AppEnvironment = "Development" };

    private static readonly EnvironmentProfile s_dev = new()
    {
        Name = "Dev",
        IsAzure = true,
        AppEnvironment = "Dev",
        AddressOctet = 10,
        AppConfigurationPublicAccess = true,
        AppConfigurationSku = "developer",
        DocsClient = true,
        SqlServerless = true,
        ApiMinReplicas = 0,
        ApiMaxReplicas = 2,
        WorkerMinReplicas = 1,
        WorkerMaxReplicas = 2,
        LogRetentionDays = 30,
        LogDailyCapGb = 1,
        IngestionAlertMb = 800,
    };

    private static readonly EnvironmentProfile s_prod = new()
    {
        Name = "Prod",
        IsAzure = true,
        AppEnvironment = "Prod",
        AddressOctet = 20,
        InternalEnvironment = true,
        ZoneRedundant = true,
        ServiceBusPrivate = true,
        AppConfigurationSku = "standard",
        KeyVaultPurgeProtection = true,
        AppConfigurationPurgeProtection = true,
        ApiMinReplicas = 2,
        ApiMaxReplicas = 10,
        WorkerMinReplicas = 2,
        WorkerMaxReplicas = 10,
        LogRetentionDays = 90,
    };

    public static EnvironmentProfile From(IHostEnvironment environment, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(configuration);

        var profile = environment.EnvironmentName.ToUpperInvariant() switch
        {
            "DEVELOPMENT" => s_local,
            "DEV" => s_dev,
            "PROD" => s_prod,
            var other => throw new InvalidOperationException(
                $"Unknown AppHost environment '{other}'. Use `aspire run` (Development) or `aspire deploy --environment dev|prod`."),
        };

        return profile with
        {
            SqlVCores = configuration.GetValue("Parameters:sql_vcores", profile.SqlVCores),
            ApiMaxReplicas = configuration.GetValue("Parameters:api_max_replicas", profile.ApiMaxReplicas),
            WorkerMaxReplicas = configuration.GetValue("Parameters:worker_max_replicas", profile.WorkerMaxReplicas),
            LogRetentionDays = configuration.GetValue("Parameters:log_retention_days", profile.LogRetentionDays),
            NatGateway = configuration.GetValue("Parameters:nat_gateway", profile.NatGateway),
            IngestionAlertMb = configuration.GetValue("Parameters:ingestion_alert_mb", profile.IngestionAlertMb),
            AlertEmails = configuration["Parameters:alert_emails"] ?? profile.AlertEmails,
            AlertWebhook = configuration["Parameters:alert_webhook"] ?? profile.AlertWebhook,
            DtsCapacityUnits = configuration.GetValue("Parameters:dts_capacity_units", profile.DtsCapacityUnits),
            MessagesPerReplica = configuration.GetValue("Parameters:messages_per_replica", profile.MessagesPerReplica),
        };
    }
}
