using Microsoft.AspNetCore.Mvc;
using OidcIdp.Infrastructure.Crypto;

namespace OidcIdp.Api.Controllers;

[ApiController]
public class JwksController : ControllerBase
{
    private readonly JwksProvider _jwksProvider;

    public JwksController(JwksProvider jwksProvider)
    {
        _jwksProvider = jwksProvider;
    }

    /// <summary>
    /// GET /.well-known/jwks.json
    /// Returns the JSON Web Key Set for token verification
    /// </summary>
    [HttpGet("/.well-known/jwks.json")]
    [Produces("application/json")]
    public IActionResult GetJwks()
    {
        var jwksJson = _jwksProvider.GetJwksJson();
        return Content(jwksJson, "application/json");
    }
}
