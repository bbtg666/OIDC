using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Mvc;
using OidcIdp.Domain.Interfaces;

namespace OidcIdp.Api.Controllers;

[ApiController]
public class UserInfoController : ControllerBase
{
    private readonly ITokenService _tokenService;

    public UserInfoController(ITokenService tokenService)
    {
        _tokenService = tokenService;
    }

    /// <summary>
    /// GET /oauth2/userinfo
    /// Returns claims based on the scopes in the access token.
    /// </summary>
    [HttpGet("/oauth2/userinfo")]
    public async Task<IActionResult> UserInfo(CancellationToken ct = default)
    {
        // Extract Bearer token from Authorization header
        var authHeader = Request.Headers.Authorization.ToString();
        if (string.IsNullOrEmpty(authHeader) || !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            Response.Headers.Append("WWW-Authenticate", "Bearer error=\"invalid_token\"");
            return Unauthorized(new { error = "invalid_token", error_description = "Bearer token is required" });
        }

        var accessToken = authHeader["Bearer ".Length..].Trim();

        try
        {
            var principal = await _tokenService.ValidateAccessTokenAsync(accessToken, ct);

            // Build claims response based on scopes in the token
            var sub = principal.FindFirst("sub")?.Value ?? principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
            if (string.IsNullOrEmpty(sub))
            {
                Response.Headers.Append("WWW-Authenticate", "Bearer error=\"invalid_token\"");
                return Unauthorized(new { error = "invalid_token", error_description = "Token missing sub claim" });
            }

            var scopeClaim = principal.FindFirst("scope")?.Value ?? string.Empty;
            var scopes = scopeClaim.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            var claims = new Dictionary<string, object?> { ["sub"] = sub };

            if (scopes.Contains("profile"))
            {
                claims["name"] = principal.FindFirst("name")?.Value;
                claims["given_name"] = principal.FindFirst("given_name")?.Value;
                claims["family_name"] = principal.FindFirst("family_name")?.Value;
                claims["picture"] = principal.FindFirst("picture")?.Value;
                claims["updated_at"] = principal.FindFirst("updated_at")?.Value;
            }

            if (scopes.Contains("email"))
            {
                claims["email"] = principal.FindFirst("email")?.Value;
                var emailVerifiedClaim = principal.FindFirst("email_verified")?.Value;
                claims["email_verified"] = emailVerifiedClaim != null
                    ? bool.TryParse(emailVerifiedClaim, out var ev) && ev
                    : (object?)null;
            }

            // Remove null values for cleaner response
            var filteredClaims = claims
                .Where(kv => kv.Value != null)
                .ToDictionary(kv => kv.Key, kv => kv.Value!);

            return Ok(filteredClaims);
        }
        catch (Exception)
        {
            Response.Headers.Append("WWW-Authenticate", "Bearer error=\"invalid_token\"");
            return Unauthorized(new { error = "invalid_token", error_description = "Token is invalid or expired" });
        }
    }
}
