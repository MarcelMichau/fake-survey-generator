using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.ModuleName.Contracts;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.ModuleName.Features.GetModuleNameItem;

internal static class GetModuleNameItemEndpoint
{
    public static void Map(IEndpointRouteBuilder module) =>
        module.MapGet("/items/{id:guid}", async Task<IResult> (Guid id, GetModuleNameItemHandler handler, CancellationToken ct) =>
                await handler.HandleAsync(id, ct) switch
                {
                    VersionedModuleNameItem found => TypedResults.Ok(found.Item).WithETag(found.ETag),
                    NotFoundError e => e.ToProblem(),
                })
            .WithName("GetModuleNameItem")
            .WithSummary("Get an item (returns its ETag)")
            .RequirePermission(ModuleNamePermissions.Read)
            .Produces<ModuleNameItemResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);
}
