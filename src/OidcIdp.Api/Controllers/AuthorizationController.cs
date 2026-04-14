using Microsoft.AspNetCore.Mvc;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;

namespace OidcIdp.Api.Controllers;

[ApiController]
public class AuthorizationController : ControllerBase
{
    private readonly IAuthorizationService _authorizationService;
    private readonly ISessionService _sessionService;
    private const string SessionCookieName = "oidc_session";

    public AuthorizationController(
        IAuthorizationService authorizationService,
        ISessionService sessionService)
    {
        _authorizationService = authorizationService;
        _sessionService = sessionService;
    }

    /// <summary>
    /// GET /oauth2/authorize
    /// </summary>
    [HttpGet("/oauth2/authorize")]
    public async Task<IActionResult> Authorize(
        [FromQuery(Name = "response_type")] string? responseType,
        [FromQuery(Name = "client_id")] string? clientId,
        [FromQuery(Name = "redirect_uri")] string? redirectUri,
        [FromQuery(Name = "scope")] string? scope,
        [FromQuery(Name = "state")] string? state,
        [FromQuery(Name = "nonce")] string? nonce,
        [FromQuery(Name = "code_challenge")] string? codeChallenge,
        [FromQuery(Name = "code_challenge_method")] string? codeChallengeMethod,
        CancellationToken ct = default)
    {
        // Validate required params
        if (string.IsNullOrEmpty(responseType) || string.IsNullOrEmpty(clientId) ||
            string.IsNullOrEmpty(redirectUri) || string.IsNullOrEmpty(scope))
        {
            return BadRequest(new { error = "invalid_request", error_description = "Missing required parameters" });
        }

        var request = new AuthorizationRequest(
            ResponseType: responseType,
            ClientId: clientId,
            RedirectUri: redirectUri,
            Scope: scope,
            State: state,
            Nonce: nonce,
            CodeChallenge: codeChallenge,
            CodeChallengeMethod: codeChallengeMethod
        );

        // Check for existing SSO session
        var sessionId = Request.Cookies[SessionCookieName];
        if (!string.IsNullOrEmpty(sessionId))
        {
            var session = await _sessionService.GetActiveSessionAsync(sessionId, ct);
            if (session != null)
            {
                // Valid SSO session — issue auth code and redirect
                var code = await _authorizationService.IssueAuthorizationCodeAsync(session.UserId, request, ct);
                var redirectUrl = BuildRedirectUrl(redirectUri, code, state);
                return Redirect(redirectUrl);
            }
        }

        // No valid session — validate request first
        var validationResult = await _authorizationService.ValidateAuthorizationRequestAsync(request, ct);
        if (!validationResult.IsValid)
        {
            // For redirect_uri errors, return directly (can't redirect to untrusted URI)
            if (validationResult.Error == "invalid_request" || validationResult.Error == "invalid_client")
            {
                return BadRequest(new { error = validationResult.Error, error_description = validationResult.ErrorDescription });
            }

            // For other errors, redirect back with error
            var errorRedirect = $"{redirectUri}?error={validationResult.Error}" +
                                $"&error_description={Uri.EscapeDataString(validationResult.ErrorDescription ?? string.Empty)}" +
                                (state != null ? $"&state={Uri.EscapeDataString(state)}" : string.Empty);
            return Redirect(errorRedirect);
        }

        // Redirect to Login UI (Razor Page) with all OIDC params preserved
        var loginUrl = $"/Login?response_type={Uri.EscapeDataString(responseType)}" +
                       $"&client_id={Uri.EscapeDataString(clientId)}" +
                       $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                       $"&scope={Uri.EscapeDataString(scope)}" +
                       (state != null ? $"&state={Uri.EscapeDataString(state)}" : string.Empty) +
                       (nonce != null ? $"&nonce={Uri.EscapeDataString(nonce)}" : string.Empty) +
                       (codeChallenge != null ? $"&code_challenge={Uri.EscapeDataString(codeChallenge)}" : string.Empty) +
                       (codeChallengeMethod != null ? $"&code_challenge_method={Uri.EscapeDataString(codeChallengeMethod)}" : string.Empty);

        return Redirect(loginUrl);
    }

    private static string BuildRedirectUrl(string redirectUri, string code, string? state)
    {
        var url = $"{redirectUri}?code={Uri.EscapeDataString(code)}";
        if (!string.IsNullOrEmpty(state))
            url += $"&state={Uri.EscapeDataString(state)}";
        return url;
    }
}
