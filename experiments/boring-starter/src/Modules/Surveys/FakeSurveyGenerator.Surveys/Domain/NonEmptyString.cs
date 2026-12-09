using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Surveys.Domain;

internal union NonEmptyStringOutcome(NonEmptyString, RuleBrokenError);

internal sealed record NonEmptyString
{
    private NonEmptyString(string value) => Value = value;

    public string Value { get; }

    public static NonEmptyStringOutcome Create(string? value, string field) =>
        string.IsNullOrWhiteSpace(value)
            ? new RuleBrokenError("surveys.empty-text", $"{field} cannot be empty.")
            : new NonEmptyString(value);

    internal static NonEmptyString Restore(string value) => new(value);

    public override string ToString() => Value;
}
