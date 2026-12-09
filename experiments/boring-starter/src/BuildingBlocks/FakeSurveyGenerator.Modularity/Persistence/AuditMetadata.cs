using System.Reflection;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Compliance.Classification;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Modularity.Persistence;

internal enum AuditTreatment
{
    Values,

    ChangedOnly,

    Excluded,
}

internal static class AuditMetadata
{
    private const string NotAuditedAnnotation = "FakeSurveyGenerator:Audit:NotAudited";
    private const string TreatmentAnnotation = "FakeSurveyGenerator:Audit:Treatment";

    public static bool IsAudited(this IEntityType entityType) =>
        !entityType.GetOrAddRuntimeAnnotationValue(
            NotAuditedAnnotation,
            static type => type!.ClrType.GetCustomAttribute<NotAuditedAttribute>() is not null,
            entityType);

    public static AuditTreatment GetAuditTreatment(this IProperty property) =>
        property.GetOrAddRuntimeAnnotationValue(TreatmentAnnotation, static p => Treatment(p!), property);

    private static AuditTreatment Treatment(IProperty property) => property switch
    {
        _ when property.IsShadowProperty() => AuditTreatment.Excluded,
        { PropertyInfo: { } info } when info.GetCustomAttribute<NotAuditedAttribute>() is not null => AuditTreatment.Excluded,
        { PropertyInfo: { } info } when info.GetCustomAttribute<DataClassificationAttribute>() is not null => AuditTreatment.ChangedOnly,
        _ => AuditTreatment.Values,
    };
}
