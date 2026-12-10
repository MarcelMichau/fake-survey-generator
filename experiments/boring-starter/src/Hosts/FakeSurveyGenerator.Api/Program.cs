using FakeSurveyGenerator.Api;
using FakeSurveyGenerator.Modules;
using FakeSurveyGenerator.Platform;
using FakeSurveyGenerator.Platform.Features;

var app = ApiHost.CreateBuilder(args).Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAppConfigurationRefresh();
app.UseAuthentication();
app.UseCallerTelemetry();
app.UseAuthorization();
app.UseRateLimiter();
app.UseRequestTimeouts();

app.MapHealthEndpoints();
app.MapApiDocs();

app.MapClientConfig();

var api = app.MapApi();

foreach (var module in ModuleCatalog.All)
{
    module.MapApi(api);
}

app.Run();
