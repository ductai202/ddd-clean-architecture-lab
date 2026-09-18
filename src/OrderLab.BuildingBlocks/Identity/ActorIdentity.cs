namespace OrderLab.BuildingBlocks.Identity;

public sealed record ActorIdentity(string Id, string Role, string AuthenticationType)
{
    public static ActorIdentity System(string id = "order-lab-worker") =>
        new(id, "system", "system");
}