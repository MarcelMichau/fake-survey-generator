using Aspire.Hosting.Azure;
using Azure.Provisioning;
using Azure.Provisioning.Network;

namespace FakeSurveyGenerator.AppHost.Infrastructure;

internal sealed record Network(
    IResourceBuilder<AzureVirtualNetworkResource> VirtualNetwork,
    IResourceBuilder<AzureSubnetResource> ContainerApps,
    IResourceBuilder<AzureSubnetResource> PrivateEndpoints,
    IResourceBuilder<AzureSubnetResource> DeploymentScripts);

internal static class Networking
{
    public static Network? AddNetworking(this IDistributedApplicationBuilder builder, EnvironmentProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!profile.IsAzure)
        {
            return null;
        }

        var vnet = builder.AddAzureVirtualNetwork("vnet", profile.VnetAddressSpace)
            .ConfigureInfrastructure(infra =>
                infra.Add(new ProvisioningOutput("addressSpace", typeof(string)) { Value = profile.VnetAddressSpace }));

        var ingressFrom = profile.InternalEnvironment ? AzureServiceTags.VirtualNetwork : AzureServiceTags.Internet;
        var aca = vnet.AddSubnet("aca", profile.Subnet("0.0/23"))
            .AllowInbound(port: "443", from: ingressFrom, protocol: SecurityRuleProtocol.Tcp)
            .AllowInbound(port: "80", from: ingressFrom, protocol: SecurityRuleProtocol.Tcp);

        var privateEndpoints = vnet.AddSubnet("private-endpoints", profile.Subnet("2.0/24"))
            .AllowInbound(port: "443", from: AzureServiceTags.VirtualNetwork, protocol: SecurityRuleProtocol.Tcp)
            .AllowInbound(port: "1433", from: AzureServiceTags.VirtualNetwork, protocol: SecurityRuleProtocol.Tcp)
            .AllowInbound(port: "5671-5672", from: AzureServiceTags.VirtualNetwork, protocol: SecurityRuleProtocol.Tcp)
            .DenyInbound(from: AzureServiceTags.Internet);

        // Aspire's in-VNet deployment script for SQL behind a private endpoint (delegated by WithAdminDeploymentScriptSubnet).
        var deploymentScripts = vnet.AddSubnet("deployment-scripts", profile.Subnet("3.0/27"))
            .DenyInbound(from: AzureServiceTags.Internet);

        foreach (var subnet in new[] { aca, privateEndpoints, deploymentScripts })
        {
            subnet.DenyOutbound(port: "22", to: AzureServiceTags.VirtualNetwork)
                .DenyOutbound(port: "3389", to: AzureServiceTags.VirtualNetwork);
        }

        vnet.ConfigureInfrastructure(infra =>
            infra.GetProvisionableResources().OfType<SubnetResource>().Single(subnet => subnet.BicepIdentifier.Contains("private_endpoints", StringComparison.Ordinal))
                .DefaultOutboundAccess = false);


        if (profile.NatGateway)
        {
            aca.WithNatGateway(builder.AddNatGateway("nat"));
        }

        return new Network(vnet, aca, privateEndpoints, deploymentScripts);
    }
}
