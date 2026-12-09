using System.Globalization;
using Microsoft.EntityFrameworkCore;
using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Domain;
using FakeSurveyGenerator.Surveys.Persistence;

namespace FakeSurveyGenerator.Surveys.Features.GetSurvey;

internal union GetSurveyResult(VersionedSurvey, NotFoundError, ForbiddenError);

internal sealed class GetSurveyHandler(SurveysDbContext db, RegisteredUsers users)
{
    public async Task<GetSurveyResult> HandleAsync(int id, CancellationToken cancellationToken) =>
        await users.CurrentAsync(cancellationToken) switch
        {
            User owner => await db.Surveys.AsNoTracking().SingleOrDefaultAsync(survey => survey.Id == id && survey.OwnerId == owner.Id, cancellationToken) is { } survey
                ? VersionedSurvey.From(survey)
                : new NotFoundError("survey", id.ToString(CultureInfo.InvariantCulture)),
            ForbiddenError e => e,
        };
}
