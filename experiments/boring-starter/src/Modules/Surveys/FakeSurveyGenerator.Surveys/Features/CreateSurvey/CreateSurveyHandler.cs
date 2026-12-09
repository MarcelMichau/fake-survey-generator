using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Domain;
using FakeSurveyGenerator.Surveys.Persistence;

namespace FakeSurveyGenerator.Surveys.Features.CreateSurvey;

internal union CreateSurveyResult(VersionedSurvey, RuleBrokenError, ForbiddenError);

internal sealed class CreateSurveyHandler(SurveysDbContext db, RegisteredUsers users, TimeProvider clock)
{
    public async Task<CreateSurveyResult> HandleAsync(CreateSurveyRequest request, CancellationToken cancellationToken) =>
        await users.CurrentAsync(cancellationToken) switch
        {
            User owner => await CreateAsync(owner, request, cancellationToken),
            ForbiddenError e => e,
        };

    private async Task<CreateSurveyResult> CreateAsync(User owner, CreateSurveyRequest request, CancellationToken cancellationToken)
    {
        var options = request.SurveyOptions.Select(option => new NewSurveyOption(option.OptionText, option.PreferredNumberOfVotes)).ToList();
        return Survey.Create(owner, request.SurveyTopic, request.RespondentType, request.NumberOfRespondents, options, clock.GetUtcNow()) switch
        {
            Survey survey => await SaveAsync(survey, cancellationToken),
            RuleBrokenError broken => broken,
        };
    }

    private async Task<VersionedSurvey> SaveAsync(Survey survey, CancellationToken cancellationToken)
    {
        db.Surveys.Add(survey);
        await db.SaveChangesAsync(cancellationToken);
        return VersionedSurvey.From(survey);
    }
}
