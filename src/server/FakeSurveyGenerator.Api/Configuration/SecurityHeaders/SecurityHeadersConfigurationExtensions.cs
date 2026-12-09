namespace FakeSurveyGenerator.Api.Configuration.SecurityHeaders;

internal static class SecurityHeadersConfigurationExtensions
{
    extension(WebApplication app)
    {
        public IApplicationBuilder UseSecurityHeadersConfiguration()
        {
            var policyCollection = new HeaderPolicyCollection()
                .AddCrossOriginOpenerPolicy(x => x.UnsafeNone());

            app.UseSecurityHeaders(policyCollection);

            return app;
        }
    }
}
