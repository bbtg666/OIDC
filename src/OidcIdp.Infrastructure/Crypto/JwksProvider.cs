using System.Text.Json;
using Microsoft.IdentityModel.Tokens;

namespace OidcIdp.Infrastructure.Crypto;

public class JwksProvider
{
    private readonly RsaKeyProvider _rsaKeyProvider;

    public JwksProvider(RsaKeyProvider rsaKeyProvider)
    {
        _rsaKeyProvider = rsaKeyProvider;
    }

    public JsonWebKeySet GetJwks()
    {
        return _rsaKeyProvider.GetJsonWebKeySet();
    }

    public string GetJwksJson()
    {
        var jwks = GetJwks();
        var keys = jwks.Keys.Select(k => new
        {
            kty = k.Kty,
            use = k.Use,
            kid = k.KeyId,
            alg = k.Alg,
            n = k.N,
            e = k.E
        });

        return JsonSerializer.Serialize(new { keys });
    }
}
