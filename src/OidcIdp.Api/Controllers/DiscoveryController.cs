using Microsoft.AspNetCore.Mvc;

namespace OidcIdp.Api.Controllers;

[ApiController]
public class DiscoveryController : ControllerBase
{
    private readonly IConfiguration _configuration;

    public DiscoveryController(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    /// <summary>
    /// GET /.well-known/openid-configuration
    /// OIDC Discovery per RFC 8414
    /// </summary>
    [HttpGet("/.well-known/openid-configuration")]
    [Produces("application/json")]
    public IActionResult GetDiscoveryDocument()
    {
        var issuer = _configuration["Jwt:Issuer"] ?? "https://localhost:5001";

        var document = new
        {
            issuer,
            authorization_endpoint = $"{issuer}/oauth2/authorize",
            token_endpoint = $"{issuer}/oauth2/token",
            userinfo_endpoint = $"{issuer}/oauth2/userinfo",
            jwks_uri = $"{issuer}/.well-known/jwks.json",
            revocation_endpoint = $"{issuer}/oauth2/revoke",
            registration_endpoint = $"{issuer}/oauth2/register",
            end_session_endpoint = $"{issuer}/oauth2/logout",
            response_types_supported = new[] { "code" },
            subject_types_supported = new[] { "public" },
            id_token_signing_alg_values_supported = new[] { "RS256" },
            scopes_supported = new[] { "openid", "profile", "email", "offline_access" },
            token_endpoint_auth_methods_supported = new[] { "client_secret_basic", "client_secret_post", "none" },
            grant_types_supported = new[] { "authorization_code", "refresh_token" },
            claims_supported = new[]
            {
                "sub", "iss", "aud", "exp", "iat",
                "name", "given_name", "family_name",
                "email", "email_verified"
            },
            code_challenge_methods_supported = new[] { "S256" }
        };

        return Ok(document);
    }
}
