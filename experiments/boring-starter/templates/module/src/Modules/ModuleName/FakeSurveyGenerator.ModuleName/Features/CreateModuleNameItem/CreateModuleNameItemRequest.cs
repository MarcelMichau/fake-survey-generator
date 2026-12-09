using System.ComponentModel.DataAnnotations;

namespace FakeSurveyGenerator.ModuleName.Features.CreateModuleNameItem;

internal sealed record CreateModuleNameItemRequest([property: Required, StringLength(100, MinimumLength = 1)] string Name);
