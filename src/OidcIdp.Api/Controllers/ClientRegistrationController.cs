using Microsoft.AspNetCore.Mvc;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;

namespace OidcIdp.Api.Controllers;

[ApiController]
public class ClientRegistrationController : ControllerBase
{
    private readonly IClientRegistry _clientRegistry;

    public ClientRegistrationController(IClientRegistry clientRegistry)
    {
        _clientRegistry = clientRegistry;
    }

    /// <summary>
    /// POST /oauth2/register
    /// Dynamic Client Registration per RFC 7591
    /// </summary>
    [HttpPost("/oauth2/register")]
    [Consumes("application/json")]
    public async Task<IActionResult> Register(
        [FromBody] ClientRegistrationRequest request,
        CancellationToken ct = default)
    {
        try
        {
            var response = await _clientRegistry.RegisterClientAsync(request, ct);
            return StatusCode(201, response);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new
            {
                error = "invalid_client_metadata",
                error_description = ex.Message
            });
        }
    }
}
