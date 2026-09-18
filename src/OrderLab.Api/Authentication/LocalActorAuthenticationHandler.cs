using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using OrderLab.BuildingBlocks.Identity;

namespace OrderLab.Api.Authentication;

public sealed class LocalActorAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "LocalActor";
    public const string ActorIdHeader = "X-Actor-Id";
    public const string ActorRoleHeader = "X-Actor-Role";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ActorIdHeader, out var actorId) ||
            string.IsNullOrWhiteSpace(actorId) ||
            actorId.ToString().Length > 128)
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var role = Request.Headers.TryGetValue(ActorRoleHeader, out var actorRole) &&
                   !string.IsNullOrWhiteSpace(actorRole)
            ? actorRole.ToString().Trim().ToLowerInvariant()
            : "customer";
        if (role is not ("customer" or "operator" or "admin"))
        {
            return Task.FromResult(AuthenticateResult.Fail("Unsupported actor role."));
        }

        var schemeName = Scheme.Name;
        var identity = new ClaimsIdentity(schemeName);
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, actorId.ToString().Trim()));
        identity.AddClaim(new Claim(ClaimTypes.Name, actorId.ToString().Trim()));
        identity.AddClaim(new Claim(ClaimTypes.Role, role));
        identity.AddClaim(new Claim("actor_type", nameof(ActorIdentity)));

        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), schemeName)));
    }
}