using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using FakeSurveyGenerator.Surveys.Domain;

namespace FakeSurveyGenerator.Surveys.Persistence.Configurations;

internal sealed class NonEmptyStringConverter() : ValueConverter<NonEmptyString, string>(value => value.Value, value => NonEmptyString.Restore(value));
