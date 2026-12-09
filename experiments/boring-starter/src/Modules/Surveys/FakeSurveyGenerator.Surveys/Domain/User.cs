using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Surveys.Domain;

internal union RegisterUserOutcome(User, RuleBrokenError);

internal sealed class User : AggregateRoot
{
    private User()
    {
    }

    private User(NonEmptyString displayName, NonEmptyString emailAddress, NonEmptyString externalUserId, DateTimeOffset createdOn)
    {
        DisplayName = displayName;
        EmailAddress = emailAddress;
        ExternalUserId = externalUserId;
        CreatedOn = createdOn;
    }

    public int Id { get; private set; }

    [PersonalData]
    public NonEmptyString DisplayName { get; private set; } = null!;

    [PersonalData]
    public NonEmptyString EmailAddress { get; private set; } = null!;

    public NonEmptyString ExternalUserId { get; private set; } = null!;

    public DateTimeOffset CreatedOn { get; private set; }

    public static RegisterUserOutcome Register(string externalUserId, string? displayName, string? emailAddress, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(externalUserId);

        if (NonEmptyString.Create(displayName, "Display name") is RuleBrokenError noName)
        {
            return noName;
        }

        if (NonEmptyString.Create(emailAddress, "Email address") is RuleBrokenError noEmail)
        {
            return noEmail;
        }

        return new User(
            NonEmptyString.Restore(displayName!), NonEmptyString.Restore(emailAddress!), NonEmptyString.Restore(externalUserId), now);
    }
}
