namespace FakeSurveyGenerator.AppHost.Infrastructure;

internal static class SqlContainerImage
{
    public const string Registry = "mcr.microsoft.com";
    public const string Image = "mssql/azure-sql-db-server";
    public const string Sha256 = "2d19877a3d2e3fa1bc189a047513649490dde56e01072c41975c8522f1ae5601";

    public static IResourceBuilder<SqlServerServerResource> WithAzureSqlDatabaseImage(this IResourceBuilder<SqlServerServerResource> builder) =>
        builder
            .WithImageRegistry(Registry)
            .WithImage(Image)
            .WithImageSHA256(Sha256);
}
