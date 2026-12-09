using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Domain;
using static FakeSurveyGenerator.Surveys.Tests.SurveyFactory;

namespace FakeSurveyGenerator.Surveys.Tests;

[TestClass]
public sealed class UserTests
{
    [TestMethod]
    public void Register_CompleteProfile_KeepsTheProfileAndCreationTime()
    {
        var user = (User.Register("subject-1", "Ada", "ada@example.test", Now) switch
        {
            User registered => registered,
            RuleBrokenError broken => throw new AssertFailedException(broken.Detail),
        });

        Assert.AreEqual("subject-1", user.ExternalUserId.Value);
        Assert.AreEqual("Ada", user.DisplayName.Value);
        Assert.AreEqual("ada@example.test", user.EmailAddress.Value);
        Assert.AreEqual(Now, user.CreatedOn);
    }

    [TestMethod]
    [DataRow(null, "ada@example.test", "Display name cannot be empty.")]
    [DataRow(" ", "ada@example.test", "Display name cannot be empty.")]
    [DataRow("Ada", null, "Email address cannot be empty.")]
    [DataRow("Ada", "", "Email address cannot be empty.")]
    public void Register_IncompleteProfile_BreaksTheEmptyTextRule(string? displayName, string? email, string detail)
    {
        var broken = User.Register("subject-1", displayName, email, Now) switch
        {
            RuleBrokenError error => error,
            User => throw new AssertFailedException("Expected a broken rule."),
        };

        Assert.AreEqual("surveys.empty-text", broken.Code);
        Assert.AreEqual(detail, broken.Detail);
    }

    [TestMethod]
    public void Register_NoSubject_Throws() =>
        Assert.ThrowsExactly<ArgumentException>(() => User.Register(" ", "Ada", "ada@example.test", Now));
}
