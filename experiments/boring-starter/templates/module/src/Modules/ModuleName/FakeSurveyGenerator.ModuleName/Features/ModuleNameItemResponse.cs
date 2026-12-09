using System.Text.Json;
using System.Text.Json.Serialization;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.ModuleName.Domain;
using FakeSurveyGenerator.ModuleName.Features.CreateModuleNameItem;

namespace FakeSurveyGenerator.ModuleName.Features;

internal sealed record ModuleNameItemResponse(Guid Id, string Name, DateTimeOffset CreatedAt)
{
    public static ModuleNameItemResponse From(ModuleNameItem item) => new(item.Id.Value, item.Name, item.CreatedAt);
}

internal sealed record VersionedModuleNameItem(ModuleNameItemResponse Item, string ETag)
{
    public static VersionedModuleNameItem From(ModuleNameItem item) => new(ModuleNameItemResponse.From(item), item.ETag());
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(ModuleNameItemResponse))]
[JsonSerializable(typeof(CreateModuleNameItemRequest))]
internal sealed partial class ModuleNameJsonContext : JsonSerializerContext;
