using Microsoft.EntityFrameworkCore;
using FakeSurveyGenerator.ModuleName.Domain;
using FakeSurveyGenerator.ModuleName.Persistence;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.ModuleName.Features.GetModuleNameItem;

internal union GetModuleNameItemResult(VersionedModuleNameItem, NotFoundError);

internal sealed class GetModuleNameItemHandler(ModuleNameDbContext db)
{
    public async Task<GetModuleNameItemResult> HandleAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Items.AsNoTracking().SingleOrDefaultAsync(item => item.Id == new ModuleNameItemId(id), cancellationToken) is { } found
            ? VersionedModuleNameItem.From(found)
            : new NotFoundError("item", id.ToString());
}
