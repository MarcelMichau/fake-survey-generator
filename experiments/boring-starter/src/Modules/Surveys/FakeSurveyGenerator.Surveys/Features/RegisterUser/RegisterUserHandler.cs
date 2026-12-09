using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Domain;
using FakeSurveyGenerator.Surveys.Persistence;

namespace FakeSurveyGenerator.Surveys.Features.RegisterUser;

internal sealed record Registration(UserResponse User, bool IsNewRegistration);

internal sealed record RegistrationProfile(string? DisplayName, string? EmailAddress);

internal union RegisterUserResult(Registration, RuleBrokenError, ForbiddenError);

internal sealed class RegisterUserHandler(SurveysDbContext db, RegisteredUsers users, TimeProvider clock)
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public async Task<RegisterUserResult> HandleAsync(RegistrationProfile profile, CancellationToken cancellationToken)
    {
        if (!users.IsUser)
        {
            return RegisteredUsers.UserRequired();
        }

        var subject = users.Subject;
        if (await users.FindAsync(subject, cancellationToken) is { } existing)
        {
            return new Registration(UserResponse.From(existing), IsNewRegistration: false);
        }

        return User.Register(subject, profile.DisplayName, profile.EmailAddress, clock.GetUtcNow()) switch
        {
            User user => await SaveAsync(user, subject, cancellationToken),
            RuleBrokenError broken => broken,
        };
    }

    private async Task<Registration> SaveAsync(User user, string subject, CancellationToken cancellationToken)
    {
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return new Registration(UserResponse.From(user), IsNewRegistration: true);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            db.ChangeTracker.Clear();
            var winner = await users.FindAsync(subject, cancellationToken) ?? throw new InvalidOperationException("The concurrent registration was not found.", exception);
            return new Registration(UserResponse.From(winner), IsNewRegistration: false);
        }
    }
}
