using Microsoft.EntityFrameworkCore;
using FakeSurveyGenerator.ModuleName.Domain;
using FakeSurveyGenerator.ModuleName.Persistence;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.ModuleName.Features.CreateModuleNameItem;

internal union CreateModuleNameItemResult(VersionedModuleNameItem, ConflictError);

internal sealed class CreateModuleNameItemHandler(ModuleNameDbContext db, TimeProvider clock)
{
    public async Task<CreateModuleNameItemResult> HandleAsync(CreateModuleNameItemRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        if (await db.Items.AnyAsync(item => item.Name == name, cancellationToken))
        {
            return new ConflictError("modulename.item.name-taken", $"An item named '{name}' already exists.");
        }

        var created = ModuleNameItem.Create(name, clock.GetUtcNow());
        db.Items.Add(created);
        await db.SaveChangesAsync(cancellationToken);
        return VersionedModuleNameItem.From(created);
    }
}
