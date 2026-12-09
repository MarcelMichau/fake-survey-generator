using FakeSurveyGenerator.ModuleName.Contracts;

namespace FakeSurveyGenerator.ModuleName.Tests;

[TestClass]
public sealed class ModuleNamePermissionsTests
{
    [TestMethod]
    public void All_EveryPermission_IsNamedAfterTheModule()
    {
        foreach (var permission in ModuleNamePermissions.All)
        {
            Assert.StartsWith("ModuleName.", permission);
        }
    }

    [TestMethod]
    public void All_IncludesTheAuditPermission() =>
        CollectionAssert.Contains(ModuleNamePermissions.All.ToList(), ModuleNamePermissions.AuditRead);
}
