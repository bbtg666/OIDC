using Microsoft.AspNetCore.Mvc;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;

namespace OidcIdp.Api.Controllers;

[ApiController]
public class TokenController : ControllerBase
{
    private readonly IAuthorizationService _authorizationService;
    private readonly ITokenService _tokenService;

    public TokenController(
        IAuthorizationService authorizationService,
        ITokenService tokenService)
    {
        _authorizationService = authorizationService;
        _tokenService = tokenService;
    }

    /// <summary>
    /// POST /oauth2/token
    /// Handles grant_type=authorization_code and grant_type=refresh_token
    /// </summary>
    [HttpPost("/oauth2/token")]
    [Consumes("application/x-www-form-urlencoded")]
    public async Task<IActionResult> Token(
        [FromForm(Name = "grant_type")] string grantType,
        [FromForm] string? code,
        [FromForm(Name = "code_verifier")] string? codeVerifier,
        [FromForm(Name = "redirect_uri")] string? redirectUri,
        [FromForm(Name = "client_id")] string? clientId,
        [FromForm(Name = "client_secret")] string? clientSecret,
        [FromForm(Name = "refresh_token")] string? refreshToken,
        CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(grantType))
            return BadRequest(new { error = "invalid_request", error_description = "grant_type is required" });

        if (grantType == "authorization_code")
        {
            if (string.IsNullOrEmpty(clientId))
                return BadRequest(new { error = "invalid_request", error_description = "client_id is required" });

            var tokenRequest = new TokenRequest(
                GrantType: grantType,
                Code: code,
                CodeVerifier: codeVerifier,
                RedirectUri: redirectUri,
                ClientId: clientId,
                ClientSecret: clientSecret
            );

            var tokenResponse = await _authorizationService.ExchangeCodeForTokensAsync(tokenRequest, ct);

            if (tokenResponse.Error != null)
                return BadRequest(new { error = tokenResponse.Error, error_description = tokenResponse.ErrorDescription });

            var tokenSet = tokenResponse.TokenSet!;
            return Ok(new
            {
                access_token = tokenSet.AccessToken,
                id_token = tokenSet.IdToken,
                refresh_token = tokenSet.RefreshToken,
                token_type = tokenSet.TokenType,
                expires_in = tokenSet.ExpiresIn
            });
        }

        if (grantType == "refresh_token")
        {
            if (string.IsNullOrEmpty(refreshToken))
                return BadRequest(new { error = "invalid_request", error_description = "refresh_token is required" });

            if (string.IsNullOrEmpty(clientId))
                return BadRequest(new { error = "invalid_request", error_description = "client_id is required" });

            try
            {
                var tokenSet = await _tokenService.RefreshTokensAsync(refreshToken, clientId, ct);
                return Ok(new
                {
                    access_token = tokenSet.AccessToken,
                    id_token = tokenSet.IdToken,
                    refresh_token = tokenSet.RefreshToken,
                    token_type = tokenSet.TokenType,
                    expires_in = tokenSet.ExpiresIn
                });
            }
            catch (Exception ex) when (ex.Message.Contains("invalid_grant"))
            {
                return BadRequest(new { error = "invalid_grant", error_description = "Refresh token is invalid or expired" });
            }
        }

        return BadRequest(new { error = "unsupported_grant_type", error_description = $"grant_type '{grantType}' is not supported" });
    }
}
