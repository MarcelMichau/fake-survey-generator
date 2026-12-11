using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modularity.Audit;
using FakeSurveyGenerator.Surveys.Contracts;
using FakeSurveyGenerator.Surveys.Persistence;

namespace FakeSurveyGenerator.Surveys.Features.GetSurveysAudit;

/// <summary>
/// <c>GET /v1/surveys/audit</c>: the module's audit trail, newest first, cursor-paginated, optionally for one entity
/// (design-audit.md). Audit access is its own permission.
/// </summary>
internal static class GetSurveysAuditEndpoint
{
    public static void Map(IEndpointRouteBuilder module) =>
        module.MapGet("/audit", async Task<IResult> (string? entityType, string? entityId, int? limit, string? cursor, SurveysDbContext db, CancellationToken ct) =>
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
            .WithName("GetSurveysAudit")
            .WithSummary("Get the Surveys module's audit trail, newest first")
            .RequirePermission(SurveysPermissions.AuditRead, SurveysRoles.Auditor)
            .Produces<AuditPage>()
            .ProducesValidationProblem();
}
