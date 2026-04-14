using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace OidcIdp.Infrastructure.Crypto;

public class RsaKeyProvider
{
    private readonly RsaSecurityKey _privateKey;
    private readonly RsaSecurityKey _publicKey;
    private readonly string _keyId;

    public RsaKeyProvider(string? privateKeyPem = null, string? publicKeyPem = null)
    {
        _keyId = "oidc-idp-key-1";

        if (!string.IsNullOrEmpty(privateKeyPem))
        {
            // Load from PEM string
            var rsa = RSA.Create();
            rsa.ImportFromPem(privateKeyPem);
            _privateKey = new RsaSecurityKey(rsa) { KeyId = _keyId };

            var rsaPublic = RSA.Create();
            if (!string.IsNullOrEmpty(publicKeyPem))
            {
                rsaPublic.ImportFromPem(publicKeyPem);
            }
            else
            {
                rsaPublic.ImportRSAPublicKey(rsa.ExportRSAPublicKey(), out _);
            }
            _publicKey = new RsaSecurityKey(rsaPublic) { KeyId = _keyId };
        }
        else
        {
            // Generate ephemeral key for development
            var rsa = RSA.Create(2048);
            _privateKey = new RsaSecurityKey(rsa) { KeyId = _keyId };

            var rsaPublic = RSA.Create();
            rsaPublic.ImportRSAPublicKey(rsa.ExportRSAPublicKey(), out _);
            _publicKey = new RsaSecurityKey(rsaPublic) { KeyId = _keyId };
        }
    }

    public static RsaKeyProvider FromConfiguration(string? privateKeyPath, string? publicKeyPath)
    {
        // Try environment variable first
        var privateKeyPem = Environment.GetEnvironmentVariable("RSA_PRIVATE_KEY");
        var publicKeyPem = Environment.GetEnvironmentVariable("RSA_PUBLIC_KEY");

        // Fall back to file
        if (string.IsNullOrEmpty(privateKeyPem) && !string.IsNullOrEmpty(privateKeyPath) && File.Exists(privateKeyPath))
        {
            privateKeyPem = File.ReadAllText(privateKeyPath);
        }

        if (string.IsNullOrEmpty(publicKeyPem) && !string.IsNullOrEmpty(publicKeyPath) && File.Exists(publicKeyPath))
        {
            publicKeyPem = File.ReadAllText(publicKeyPath);
        }

        return new RsaKeyProvider(privateKeyPem, publicKeyPem);
    }

    public SigningCredentials GetSigningCredentials()
    {
        return new SigningCredentials(_privateKey, SecurityAlgorithms.RsaSha256);
    }

    public RsaSecurityKey GetPublicKey() => _publicKey;

    public RsaSecurityKey GetPrivateKey() => _privateKey;

    public JsonWebKeySet GetJsonWebKeySet()
    {
        var jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(_publicKey);
        jwk.Use = "sig";
        jwk.Alg = SecurityAlgorithms.RsaSha256;

        var jwks = new JsonWebKeySet();
        jwks.Keys.Add(jwk);
        return jwks;
    }
}
