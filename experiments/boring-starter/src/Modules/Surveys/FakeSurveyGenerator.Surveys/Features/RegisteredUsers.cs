using Microsoft.EntityFrameworkCore;
using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Domain;
using FakeSurveyGenerator.Surveys.Persistence;

namespace FakeSurveyGenerator.Surveys.Features;

internal union RegisteredUserResult(User, ForbiddenError);

internal sealed class RegisteredUsers(SurveysDbContext db, ICurrentActor actor)
{
    public static ForbiddenError RegistrationRequired() => new("surveys.user-not-registered", "Register the current user before using Surveys.");

    public string Subject => actor.Actor.Id;

    public Task<User?> FindAsync(string subject, CancellationToken cancellationToken) =>
        db.Users.SingleOrDefaultAsync(user => user.ExternalUserId == NonEmptyString.Restore(subject), cancellationToken);

    public async Task<RegisteredUserResult> CurrentAsync(CancellationToken cancellationToken) =>
        await FindAsync(Subject, cancellationToken) is { } user ? user : RegistrationRequired();
}
