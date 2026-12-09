using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FakeSurveyGenerator.Testing;

public static class TestTokens
{
    private const string Issuer = "fakesurveygenerator-tests";
    private const string Audience = "fakesurveygenerator-api-tests";
    public const string ClientAppId = "00000000-0000-0000-0000-00000000c11e";

    private static byte[] SigningKey { get; } = RandomNumberGenerator.GetBytes(32);

    public static IReadOnlyDictionary<string, string?> ApiSettings { get; } = new Dictionary<string, string?>
    {
        ["Authentication:Schemes:Bearer:ValidIssuer"] = Issuer,
        ["Authentication:Schemes:Bearer:ValidAudiences:0"] = Audience,
        ["Authentication:Schemes:Bearer:SigningKeys:0:Issuer"] = Issuer,
        ["Authentication:Schemes:Bearer:SigningKeys:0:Value"] = Convert.ToBase64String(SigningKey),
    };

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

    private static string Create(string objectId, IEnumerable<Claim> permissions)
    {
        List<Claim> claims = [new("oid", objectId), new("sub", objectId), new("azp", ClientAppId), .. permissions];

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Subject = new ClaimsIdentity(claims),
            Expires = TimeProvider.System.GetUtcNow().UtcDateTime.AddMinutes(30),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(SigningKey), SecurityAlgorithms.HmacSha256),
        });
    }
}
