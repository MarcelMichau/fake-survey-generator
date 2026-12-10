using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FakeSurveyGenerator.Testing;

public static class TestTokens
{
    private const string Issuer = "fakesurveygenerator-tests";
    public const string CustomerIssuer = "fakesurveygenerator-tests-customers";
    private const string Audience = "fakesurveygenerator-api-tests";
    public const string ClientAppId = "00000000-0000-0000-0000-00000000c11e";

    private static byte[] SigningKey { get; } = RandomNumberGenerator.GetBytes(32);

    private static byte[] CustomerSigningKey { get; } = RandomNumberGenerator.GetBytes(32);

    public static IReadOnlyDictionary<string, string?> ApiSettings { get; } = new Dictionary<string, string?>
    {
        ["Authentication:Schemes:Bearer:ValidIssuer"] = Issuer,
        ["Authentication:Schemes:Bearer:ValidAudiences:0"] = Audience,
        ["Authentication:Schemes:Bearer:SigningKeys:0:Issuer"] = Issuer,
        ["Authentication:Schemes:Bearer:SigningKeys:0:Value"] = Convert.ToBase64String(SigningKey),
    };

    public static IReadOnlyDictionary<string, string?> CustomerIdentitySettings { get; } = new Dictionary<string, string?>
    {
        ["Authentication:Schemes:ExternalId:ValidIssuer"] = CustomerIssuer,
        ["Authentication:Schemes:ExternalId:ValidAudiences:0"] = Audience,
        ["Authentication:Schemes:ExternalId:SigningKeys:0:Issuer"] = CustomerIssuer,
        ["Authentication:Schemes:ExternalId:SigningKeys:0:Value"] = Convert.ToBase64String(CustomerSigningKey),
    };

    public static string ForCustomer(string objectId, IEnumerable<string> roles, params string[] scopes) =>
        Create(objectId, [
            .. scopes.Length == 0 ? [] : new[] { new Claim("scp", string.Join(' ', scopes)) },
            .. roles.Select(role => new Claim("roles", role)),
        ], CustomerIssuer, CustomerSigningKey);

    public static string ForUserWithRoles(string objectId, IEnumerable<string> roles, params string[] scopes) =>
        Create(objectId, [new Claim("scp", string.Join(' ', scopes)), .. roles.Select(role => new Claim("roles", role))]);

    public static string ForUser(string objectId, params string[] scopes) =>
        Create(objectId, [new Claim("scp", string.Join(' ', scopes))]);

    public static string ForUserWithProfile(string objectId, string? name, string? email, params string[] scopes) =>
        Create(objectId, [
            new Claim("scp", string.Join(' ', scopes)),
            .. name is null ? [] : new[] { new Claim("name", name) },
            .. email is null ? [] : new[] { new Claim("email", email) },
        ]);

    public static string ForService(string objectId, params string[] roles) =>
        Create(objectId, [.. roles.Select(role => new Claim("roles", role))]);

    private static string Create(string objectId, IEnumerable<Claim> permissions) => Create(objectId, permissions, Issuer, SigningKey);

    private static string Create(string objectId, IEnumerable<Claim> permissions, string issuer, byte[] signingKey)
    {
        List<Claim> claims = [new("oid", objectId), new("sub", objectId), new("azp", ClientAppId), .. permissions];

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = Audience,
            Subject = new ClaimsIdentity(claims),
            Expires = TimeProvider.System.GetUtcNow().UtcDateTime.AddMinutes(30),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(signingKey), SecurityAlgorithms.HmacSha256),
        });
    }
}
