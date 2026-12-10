using Aspire.Hosting.Foundry;
using Azure.Provisioning;
using Azure.Provisioning.Authorization;
using Azure.Provisioning.CognitiveServices;
using Azure.Provisioning.Primitives;

namespace FakeSurveyGenerator.AppHost.Infrastructure;

internal sealed record SurveyAnalysisModel(IResourceBuilder<FoundryResource> Foundry, IResourceBuilder<FoundryDeploymentResource> Deployment);

internal static class Analysis
{
    public const string DeploymentName = "decision-1-1";

    private const string ModelName = "Microsoft-Decision-1.1";

    private const string ModelVersion = "1";

    private const string ModelFormat = "Microsoft";

    private const int RequestsPerMinute = 100;

    private const string DeveloperPrincipalSetting = "Parameters:foundry_developer_principal_id";

    public static SurveyAnalysisModel? AddSurveyAnalysis(this IDistributedApplicationBuilder builder, EnvironmentProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!profile.IsAzure)
        {
            return null;
        }

        var developerPrincipal = string.IsNullOrWhiteSpace(builder.Configuration[DeveloperPrincipalSetting])
            ? null
            : builder.AddParameterFromConfiguration("foundry-developer-principal-id", DeveloperPrincipalSetting);

        var foundry = builder.AddFoundry("foundry")
            .ConfigureInfrastructure(infra =>
            {
                var account = infra.GetProvisionableResources().OfType<CognitiveServicesAccount>().Single();
                foreach (var agentsHost in infra.GetProvisionableResources()
                             .OfType<ProvisionableResource>()
                             .Where(resource => resource.BicepIdentifier.EndsWith("_caphost", StringComparison.Ordinal)).ToList())
                {
                    infra.Remove(agentsHost);
                }

                account.Properties.DisableLocalAuth = true;
                account.Properties.PublicNetworkAccess = ServiceAccountPublicNetworkAccess.Enabled;
                if (developerPrincipal is not null)
                {
                    var principalId = developerPrincipal.AsProvisioningParameter(infra);
                    infra.Add(account.CreateRoleAssignment(
                        CognitiveServicesBuiltInRole.CognitiveServicesUser, RoleManagementPrincipalType.User, principalId, "developer"));
                }
            });

        var deployment = foundry.AddDeployment(DeploymentName, ModelName, ModelVersion, ModelFormat)
            .WithProperties(model =>
            {
                model.DeploymentName = DeploymentName;
                model.SkuName = "GlobalStandard";
                model.SkuCapacity = RequestsPerMinute;
            });

        return new SurveyAnalysisModel(foundry, deployment);
    }
}
