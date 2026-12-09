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
}
