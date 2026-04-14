using Microsoft.AspNetCore.Http;
using OidcIdpSessionExtensions = OidcIdp.Api.Helpers.SessionExtensions;

namespace OidcIdp.UnitTests;

/// <summary>
/// Unit tests for <see cref="OidcIdp.Api.Helpers.SessionExtensions"/>.
/// Requirements: 12.3, 12.7
/// </summary>
public class SessionExtensionsTests
{
    // ── SessionCookieName constant ────────────────────────────────────────────

    [Fact]
    public void SessionCookieName_IsCorrectValue()
    {
        Assert.Equal("oidc_session", OidcIdpSessionExtensions.SessionCookieName);
    }

    // ── GetSessionId ──────────────────────────────────────────────────────────

    [Fact]
    public void GetSessionId_WithCookie_ReturnsCookieValue()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["Cookie"] =
            $"{OidcIdpSessionExtensions.SessionCookieName}=my-session-id-123";

        var result = OidcIdpSessionExtensions.GetSessionId(context);

        Assert.Equal("my-session-id-123", result);
    }

    [Fact]
    public void GetSessionId_NoCookie_ReturnsNull()
    {
        var context = new DefaultHttpContext();
        // No cookies set at all

        var result = OidcIdpSessionExtensions.GetSessionId(context);

        Assert.Null(result);
    }

    [Fact]
    public void GetSessionId_DifferentCookiePresent_ReturnsNull()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["Cookie"] = "some_other_cookie=value";

        var result = OidcIdpSessionExtensions.GetSessionId(context);

        Assert.Null(result);
    }

    [Fact]
    public void GetSessionId_MultipleCookies_ReturnsCorrectOne()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["Cookie"] =
            $"other_cookie=abc; {OidcIdpSessionExtensions.SessionCookieName}=target-session; another=xyz";

        var result = OidcIdpSessionExtensions.GetSessionId(context);

        Assert.Equal("target-session", result);
    }
}
