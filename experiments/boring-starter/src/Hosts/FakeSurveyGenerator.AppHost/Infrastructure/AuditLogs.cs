using Aspire.Hosting.Azure;
using Azure.Core;
using Azure.Provisioning;
using Azure.Provisioning.Expressions;
using Azure.Provisioning.Primitives;

namespace FakeSurveyGenerator.AppHost.Infrastructure;

internal static class AuditLogs
{
    public static void WithAuditLogs<T, TResource>(
        this IResourceBuilder<T> resource, Telemetry telemetry, string category, bool isGroup = false)
        where T : AzureProvisioningResource
        where TResource : ProvisionableResource
    {
        ArgumentNullException.ThrowIfNull(telemetry);
        if (telemetry.Logs is not { } logs)
        {
            return;
        }

        resource.ConfigureInfrastructure(infra =>
        {
            var target = infra.GetProvisionableResources().OfType<TResource>().Single();
            var setting = new DiagnosticSetting($"{target.BicepIdentifier}_audit")
            {
                Name = "audit",
                WorkspaceId = logs.GetOutput("logAnalyticsWorkspaceId").AsProvisioningParameter(infra, "logAnalyticsWorkspaceId"),
                Scope = new IdentifierExpression(target.BicepIdentifier),
            };
            var log = new DiagnosticLog { Enabled = true };
            if (isGroup)
            {
                log.CategoryGroup = category;
            }
            else
            {
                log.Category = category;
            }

            setting.Logs.Add(log);
            infra.Add(setting);
        });
    }

    private sealed class DiagnosticSetting(string bicepIdentifier)
        : ProvisionableResource(bicepIdentifier, new ResourceType("Microsoft.Insights/diagnosticSettings"), "2021-05-01-preview")
    {
        private BicepValue<string>? _name;
        private BicepValue<string>? _scope;
        private BicepValue<string>? _workspaceId;
        private BicepList<DiagnosticLog>? _logs;

        public BicepValue<string> Name
        {
            get { Initialize(); return _name!; }
            set { Initialize(); _name!.Assign(value); }
        }

        public BicepValue<string> Scope
        {
            get { Initialize(); return _scope!; }
            set { Initialize(); _scope!.Assign(value); }
        }

        public BicepValue<string> WorkspaceId
        {
            get { Initialize(); return _workspaceId!; }
            set { Initialize(); _workspaceId!.Assign(value); }
        }

        public BicepList<DiagnosticLog> Logs
        {
            get { Initialize(); return _logs!; }
        }

        protected override void DefineProvisionableProperties()
        {
            base.DefineProvisionableProperties();
            _name = DefineProperty<string>(nameof(Name), ["name"], isRequired: true);
            _scope = DefineProperty<string>(nameof(Scope), ["scope"]);
            _workspaceId = DefineProperty<string>(nameof(WorkspaceId), ["properties", "workspaceId"]);
            _logs = DefineListProperty<DiagnosticLog>(nameof(Logs), ["properties", "logs"]);
        }
    }

    private sealed class DiagnosticLog : ProvisionableConstruct
    {
        private BicepValue<string>? _category;
        private BicepValue<string>? _categoryGroup;
        private BicepValue<bool>? _enabled;

        public BicepValue<string> Category
        {
            get { Initialize(); return _category!; }
            set { Initialize(); _category!.Assign(value); }
        }

        public BicepValue<string> CategoryGroup
        {
            get { Initialize(); return _categoryGroup!; }
            set { Initialize(); _categoryGroup!.Assign(value); }
        }

        public BicepValue<bool> Enabled
        {
            get { Initialize(); return _enabled!; }
            set { Initialize(); _enabled!.Assign(value); }
        }

        protected override void DefineProvisionableProperties()
        {
            base.DefineProvisionableProperties();
            _category = DefineProperty<string>(nameof(Category), ["category"]);
            _categoryGroup = DefineProperty<string>(nameof(CategoryGroup), ["categoryGroup"]);
            _enabled = DefineProperty<bool>(nameof(Enabled), ["enabled"]);
        }
    }
}
