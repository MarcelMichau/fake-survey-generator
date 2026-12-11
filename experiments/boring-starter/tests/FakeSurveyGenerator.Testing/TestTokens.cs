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

    private static readonly HashSet<string> s_reservedClaims = ["oid", "sub", "azp", "scp", "roles", "aud", "iss"];

    public static string ForUser(string objectId, params string[] scopes) =>
        Create(new TestCaller { ObjectId = objectId, Scopes = scopes });

    public static string ForService(string objectId, params string[] roles) =>
        Create(new TestCaller { ObjectId = objectId, AppRoles = roles });

    public static string Create(TestCaller caller) => Create(caller, Issuer, SigningKey);

    public static string ForCustomer(TestCaller caller) => Create(caller, CustomerIssuer, CustomerSigningKey);

    private static string Create(TestCaller caller, string issuer, byte[] signingKey)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (caller.Scopes.Count > 0 && caller.AppRoles.Count > 0)
        {
            throw new ArgumentException("A test caller is a user (scopes) or a service (app roles), not both.", nameof(caller));
        }

        if (caller.Claims.FirstOrDefault(claim => s_reservedClaims.Contains(claim.Type)) is { } reserved)
        {
            throw new ArgumentException($"Set '{reserved.Type}' through TestCaller's ObjectId, Scopes, AppRoles or UserRoles, not Claims.", nameof(caller));
        }

        List<Claim> claims =
        [
            new("oid", caller.ObjectId), new("sub", caller.ObjectId), new("azp", ClientAppId),
            .. caller.Scopes.Count > 0 ? [new Claim("scp", string.Join(' ', caller.Scopes))] : Array.Empty<Claim>(),
            .. caller.AppRoles.Concat(caller.UserRoles).Select(role => new Claim("roles", role)),
            .. caller.Claims,
        ];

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
