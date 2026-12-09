using System.Globalization;
using Microsoft.EntityFrameworkCore;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Domain;
using FakeSurveyGenerator.Surveys.Persistence;

namespace FakeSurveyGenerator.Surveys.Features.DeleteSurvey;

internal union DeleteSurveyResult(SurveyDeleted, NotFoundError, ForbiddenError, PreconditionFailedError);

internal sealed class DeleteSurveyHandler(SurveysDbContext db, RegisteredUsers users)
{
    public async Task<DeleteSurveyResult> HandleAsync(int id, IfMatch expected, CancellationToken cancellationToken) =>
        await users.CurrentAsync(cancellationToken) switch
        {
            User owner => await DeleteAsync(owner, id, expected, cancellationToken),
            ForbiddenError e => e,
        };

    private async Task<DeleteSurveyResult> DeleteAsync(User owner, int id, IfMatch expected, CancellationToken cancellationToken)
    {
        var key = id.ToString(CultureInfo.InvariantCulture);
        var survey = await db.Surveys.SingleOrDefaultAsync(survey => survey.Id == id && survey.OwnerId == owner.Id, cancellationToken);
        if (survey is null)
        {
            return new NotFoundError("survey", key);
        }

        if (!expected.Matches(survey))
        {
            return new PreconditionFailedError("survey", key);
        }

        db.UseExpectedVersion(survey, expected);
        db.Surveys.Remove(survey);
        return await db.TrySaveChangesAsync("survey", key, cancellationToken) is { } conflict ? conflict : new SurveyDeleted();
    }
}
