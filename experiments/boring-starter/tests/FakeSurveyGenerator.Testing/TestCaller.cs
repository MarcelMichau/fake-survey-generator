using System.Security.Claims;

namespace FakeSurveyGenerator.Testing;

public sealed record TestCaller
{
    public required string ObjectId { get; init; }

    public IReadOnlyList<string> Scopes { get; init; } = [];

    public IReadOnlyList<string> AppRoles { get; init; } = [];

    public IReadOnlyList<string> UserRoles { get; init; } = [];

    public IReadOnlyList<Claim> Claims { get; init; } = [];

    public static TestCaller User(params string[] scopes) => new() { ObjectId = ApiFactory.NewObjectId(), Scopes = scopes };

    public static TestCaller Service(params string[] appRoles) => new() { ObjectId = ApiFactory.NewObjectId(), AppRoles = appRoles };

    public override string ToString()
    {
        List<string> parts = [];
        if (Scopes.Count > 0)
        {
            parts.Add($"scope {string.Join(' ', Scopes)}");
        }

        if (UserRoles.Count > 0)
        {
            parts.Add($"user role {string.Join(' ', UserRoles)}");
        }

        if (AppRoles.Count > 0)
        {
            parts.Add($"app role {string.Join(' ', AppRoles)}");
        }

        if (Claims.Count > 0)
        {
            parts.Add($"claims {string.Join(' ', Claims.Select(claim => claim.Type))}");
        }

        return parts.Count == 0 ? "caller without permissions" : $"{(Scopes.Count > 0 ? "user" : "service")} with {string.Join(", ", parts)}";
    }
}
