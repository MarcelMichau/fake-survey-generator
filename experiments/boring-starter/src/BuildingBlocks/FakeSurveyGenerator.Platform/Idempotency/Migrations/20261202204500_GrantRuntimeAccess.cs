using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using FakeSurveyGenerator.Modularity.Persistence;

namespace FakeSurveyGenerator.Platform.Idempotency.Migrations;

[DbContext(typeof(PlatformDbContext))]
[Migration("20261202204500_GrantRuntimeAccess")]
public sealed class GrantRuntimeAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.GrantRuntimeAccess("platform");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RevokeRuntimeAccess("platform");
    }
}
