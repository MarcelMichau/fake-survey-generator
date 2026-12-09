using FakeSurveyGenerator.AppHost.Infrastructure;

namespace FakeSurveyGenerator.TestAppHost;

public sealed class TestAppHost
{
    public static void Main(string[] args)
    {
        var builder = DistributedApplication.CreateBuilder(args);
        builder.AddSqlServer("sql").WithAzureSqlDatabaseImage().AddDatabase("app-db");
        builder.Build().Run();
    }
}
