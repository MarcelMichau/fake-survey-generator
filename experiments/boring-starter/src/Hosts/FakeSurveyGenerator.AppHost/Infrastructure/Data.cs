using Aspire.Hosting.Azure;
using Azure.Provisioning.AppContainers;
using Azure.Provisioning.Sql;
using Azure.Provisioning.Storage;

namespace FakeSurveyGenerator.AppHost.Infrastructure;

internal static class Data
{
    private const string DatabaseName = "app-db";

    internal static ContainerAppEnvironmentVariable RuntimeDatabaseVariable(AzureResourceInfrastructure infra, IResourceBuilder<AzureSqlDatabaseResource> database) =>
        new()
        {
            Name = $"ConnectionStrings__{database.Resource.Name}",
            Value = database.Resource.ConnectionStringExpression.AsProvisioningParameter(infra, "appDatabase"),
        };

    public static IResourceBuilder<AzureSqlDatabaseResource> AddData(this IDistributedApplicationBuilder builder, EnvironmentProfile profile, Network? network)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var sql = builder.AddAzureSqlServer("sql")
            .RunAsContainer(container => container.WithAzureSqlDatabaseImage().WithDataVolume());

        var database = sql.AddDatabase(DatabaseName).WithDefaultAzureSku();

        if (network is not null)
        {
            sql.WithAdminDeploymentScriptSubnet(network.DeploymentScripts);
            network.PrivateEndpoints.AddPrivateEndpoint(sql);

            var scriptStorage = builder.AddAzureStorage("sqlstore")
                .ConfigureInfrastructure(infra =>
                {
                    var account = infra.GetProvisionableResources().OfType<StorageAccount>().Single();
                    account.AllowBlobPublicAccess = false;
                    account.PublicNetworkAccess = StoragePublicNetworkAccess.Disabled;
                });
            sql.WithAdminDeploymentScriptStorage(scriptStorage);
        }

        sql.ConfigureInfrastructure(infra =>
        {
            var server = infra.GetProvisionableResources().OfType<SqlServer>().Single();
            server.PublicNetworkAccess = ServerNetworkAccessFlag.Disabled;
            server.MinTlsVersion = SqlMinimalTlsVersion.Tls1_2;

            var db = infra.GetProvisionableResources().OfType<SqlDatabase>().Single();
            if (profile.SqlServerless)
            {
                // General Purpose serverless: pauses after an hour idle, so dev costs storage only overnight.
                db.Sku = new SqlSku { Name = "GP_S_Gen5", Tier = "GeneralPurpose", Family = "Gen5", Capacity = 2 };
                db.AutoPauseDelay = 60;
                db.MinCapacity = 0.5;
            }
            else
            {
                db.Sku = new SqlSku { Name = "GP_Gen5", Tier = "GeneralPurpose", Family = "Gen5", Capacity = profile.SqlVCores };
            }

            db.IsZoneRedundant = profile.ZoneRedundant;
        });

        return database;
    }
}
