namespace FakeSurveyGenerator.SharedKernel;

public enum ActorType
{
    User,
    Service,
    System,
}

public sealed record Actor(string Id, ActorType Type, string? ClientAppId = null, string? OnBehalfOfId = null)
{
    public string InitiatorId => OnBehalfOfId ?? Id;
}

public interface ICurrentActor
{
    Actor Actor { get; }
}

public interface IActorContext
{
    void Use(Actor actor);
}
