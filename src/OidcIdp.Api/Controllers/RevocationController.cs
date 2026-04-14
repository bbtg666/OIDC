using Microsoft.AspNetCore.Mvc;
using OidcIdp.Domain.Interfaces;

namespace OidcIdp.Api.Controllers;

[ApiController]
public class RevocationController : ControllerBase
{
    private readonly ITokenService _tokenService;

    public RevocationController(ITokenService tokenService)
    {
        _tokenService = tokenService;
    }

    /// <summary>
    /// POST /oauth2/revoke
    /// RFC 7009 — always returns HTTP 200 (idempotent)
    /// </summary>
    [HttpPost("/oauth2/revoke")]
    [Consumes("application/x-www-form-urlencoded")]
    public async Task<IActionResult> Revoke(
        [FromForm] string token,
        [FromForm(Name = "token_type_hint")] string? tokenTypeHint,
        [FromForm(Name = "client_id")] string? clientId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(token))
            return Ok(); // RFC 7009: always 200

        try
        {
            await _tokenService.RevokeTokenAsync(token, tokenTypeHint ?? string.Empty, clientId ?? string.Empty, ct);
        }
        catch
        {
            // RFC 7009: revocation is idempotent — always return 200
        }

        return Ok();
    }
}
