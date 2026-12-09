using Microsoft.EntityFrameworkCore;
using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Domain;
using FakeSurveyGenerator.Surveys.Persistence;

namespace FakeSurveyGenerator.Surveys.Features.ListSurveys;

internal union ListSurveysResult(UserSurveyResponse[], ForbiddenError);

internal sealed class ListSurveysHandler(SurveysDbContext db, RegisteredUsers users)
{
    public async Task<ListSurveysResult> HandleAsync(CancellationToken cancellationToken) =>
        await users.CurrentAsync(cancellationToken) switch
        {
            User owner => await ListAsync(owner, cancellationToken),
            ForbiddenError e => e,
        };

    private async Task<ListSurveysResult> ListAsync(User owner, CancellationToken cancellationToken)
    {
        var surveys = await db.Surveys.AsNoTracking()
            .Where(survey => survey.OwnerId == owner.Id)
            .OrderByDescending(survey => survey.CreatedOn).ThenByDescending(survey => survey.Id)
            .ToListAsync(cancellationToken);
        return surveys.Select(UserSurveyResponse.From).ToArray();
    }
}
