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

    [TestMethod]
    public void Roles_EveryRole_IsNamedAfterTheModule()
    {
        foreach (var role in ModuleNameRoles.All)
        {
            Assert.StartsWith("ModuleName.", role);
        }
    }

    [TestMethod]
    public void Roles_IncludeTheAuditor() =>
        CollectionAssert.Contains(ModuleNameRoles.All.ToList(), ModuleNameRoles.Auditor);
}
