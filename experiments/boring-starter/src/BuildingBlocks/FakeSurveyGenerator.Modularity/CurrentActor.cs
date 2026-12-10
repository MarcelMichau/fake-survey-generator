using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Identity.Web;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Modularity;

internal sealed class CurrentActor(IHttpContextAccessor? httpContextAccessor = null) : ICurrentActor, IActorContext
{
    private Actor? _actor;

    public Actor Actor => _actor ??= TokenActor.From(httpContextAccessor?.HttpContext?.User)
        ?? throw new InvalidOperationException("This unit of work has no actor: no authenticated caller and none set through IActorContext.");

    public void Use(Actor actor) => _actor = actor;
}

public static class TokenActor
{
    public static Actor? From(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var id = user.GetObjectId() ?? user.FindFirst("sub")?.Value ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (id is null)
        {
            return null;
        }

        var isUser = IsDelegated(user);
        var clientApp = user.FindFirst("azp")?.Value ?? user.FindFirst("appid")?.Value;
        return new Actor(id, isUser ? ActorType.User : ActorType.Service, clientApp);
    }

    public static bool IsDelegated(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.HasClaim(c => c.Type is ClaimConstants.Scp or ClaimConstants.Scope);
    }
}

public static class CurrentActorRegistration
{
    public static IServiceCollection AddCurrentActor(this IServiceCollection services)
    {
        services.TryAddScoped<CurrentActor>(provider => new CurrentActor(provider.GetService<IHttpContextAccessor>()));
        services.TryAddScoped<ICurrentActor>(provider => provider.GetRequiredService<CurrentActor>());
        services.TryAddScoped<IActorContext>(provider => provider.GetRequiredService<CurrentActor>());
        return services;
    }
}
