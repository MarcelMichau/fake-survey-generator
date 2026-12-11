using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modularity.Audit;
using FakeSurveyGenerator.ModuleName.Contracts;
using FakeSurveyGenerator.ModuleName.Persistence;

namespace FakeSurveyGenerator.ModuleName.Features.GetModuleNameAudit;

/// <summary>
/// <c>GET /v1/modulename/audit</c>: the module's audit trail, newest first, cursor-paginated, optionally for one entity
/// (design-audit.md). Audit access is its own permission.
/// </summary>
internal static class GetModuleNameAuditEndpoint
{
    public static void Map(IEndpointRouteBuilder module) =>
        module.MapGet("/audit", async Task<IResult> (string? entityType, string? entityId, int? limit, string? cursor, ModuleNameDbContext db, CancellationToken ct) =>
            {
                if (!AuditTrail.TryReadPaging(limit, cursor, out var paging, out var problem))
                {
                    return problem;
                }

                var entries = db.AuditEntries.AsQueryable();
                if (entityType is not null)
                {
                    entries = entries.Where(entry => entry.EntityType == entityType);
                }

                if (entityId is not null)
                {
                    entries = entries.Where(entry => entry.EntityId == entityId);
                }

                return TypedResults.Ok(await AuditTrail.ReadPageAsync(entries, paging, ct));
            })
            .WithName("GetModuleNameAudit")
            .WithSummary("Get the ModuleName module's audit trail, newest first")
            .RequirePermission(ModuleNamePermissions.AuditRead, ModuleNameRoles.Auditor)
            .Produces<AuditPage>()
            .ProducesValidationProblem();
}
