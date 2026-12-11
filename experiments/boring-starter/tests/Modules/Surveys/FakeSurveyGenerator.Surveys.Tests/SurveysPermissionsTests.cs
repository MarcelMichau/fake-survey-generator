using FakeSurveyGenerator.Surveys.Contracts;

namespace FakeSurveyGenerator.Surveys.Tests;

[TestClass]
public sealed class SurveysPermissionsTests
{
    [TestMethod]
    public void All_EveryPermission_IsNamedAfterTheModule()
    {
        foreach (var permission in SurveysPermissions.All)
        {
            Assert.StartsWith("Surveys.", permission);
        }
    }

    [TestMethod]
    public void All_IncludesTheAuditPermission() =>
        CollectionAssert.Contains(SurveysPermissions.All.ToList(), SurveysPermissions.AuditRead);

    [TestMethod]
    public void Roles_EveryRole_IsNamedAfterTheModule()
    {
        foreach (var role in SurveysRoles.All)
        {
            Assert.StartsWith("Surveys.", role);
        }
    }

    [TestMethod]
    public void Roles_IncludeTheAuditor() =>
        CollectionAssert.Contains(SurveysRoles.All.ToList(), SurveysRoles.Auditor);
}
