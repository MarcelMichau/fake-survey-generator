using Microsoft.EntityFrameworkCore;
using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Domain;
using FakeSurveyGenerator.Surveys.Persistence;

namespace FakeSurveyGenerator.Surveys.Features;

internal union RegisteredUserResult(User, ForbiddenError);

internal sealed class RegisteredUsers(SurveysDbContext db, ICurrentActor actor)
{
    public static ForbiddenError UserRequired() => new("surveys.user-required", "Only a signed-in user can use Surveys.");

    public static ForbiddenError RegistrationRequired() => new("surveys.user-not-registered", "Register the current user before using Surveys.");

    public bool IsUser => actor.Actor.Type == ActorType.User;

    public string Subject => actor.Actor.Id;

    public Task<User?> FindAsync(string subject, CancellationToken cancellationToken) =>
        db.Users.SingleOrDefaultAsync(user => user.ExternalUserId == NonEmptyString.Restore(subject), cancellationToken);

    public async Task<RegisteredUserResult> CurrentAsync(CancellationToken cancellationToken)
    {
        if (!IsUser)
        {
            return UserRequired();
        }

        return await FindAsync(Subject, cancellationToken) is { } user ? user : RegistrationRequired();
    }
}
