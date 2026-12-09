using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modularity.Persistence;
using FakeSurveyGenerator.Surveys.Persistence;

namespace FakeSurveyGenerator.Surveys.IntegrationTests;

internal static class SurveysDatabase
{
    public static async Task<T> QueryAsync<T>(Func<SurveysDbContext, Task<T>> query)
    {
        await using var scope = SurveysApi.Api.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<SurveysDbContext>());
    }

    public static Task<List<OutboxMessage>> OutboxForAsync(int surveyId) =>
        QueryAsync(db => db.OutboxMessages.AsNoTracking()
            .Where(message => message.OrderingKey == surveyId.ToString(CultureInfo.InvariantCulture))
            .ToListAsync());

    public static Task<List<AuditEntry>> AuditForAsync(string entityType, int id) =>
        QueryAsync(db => db.AuditEntries.AsNoTracking()
            .Where(entry => entry.EntityType == entityType && entry.EntityId == id.ToString(CultureInfo.InvariantCulture))
            .OrderBy(entry => entry.OccurredAt)
            .ToListAsync());

    public static Task<int> SurveyCountForAsync(string externalUserId) =>
        QueryAsync(db => db.Surveys.CountAsync(survey =>
            db.Users.Any(user => user.Id == survey.OwnerId && user.ExternalUserId == Domain.NonEmptyString.Restore(externalUserId))));
}
