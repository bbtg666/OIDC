namespace OidcIdp.Api.Helpers;

/// <summary>
/// Extension methods for reading session data from HTTP context cookies.
/// Centralizes the cookie name constant and cookie reading logic.
/// Requirements: 12.3, 12.7
/// </summary>
public static class SessionExtensions
{
    /// <summary>
    /// The name of the session cookie set by the IdP after a successful login.
    /// </summary>
    public const string SessionCookieName = "oidc_session";

    /// <summary>
    /// Reads the session ID from the <c>oidc_session</c> cookie on the incoming request.
    /// Returns <c>null</c> when the cookie is absent.
    /// </summary>
    /// <param name="context">The current HTTP context.</param>
    /// <returns>The raw session ID string, or <c>null</c> if the cookie is not present.</returns>
    public static string? GetSessionId(this HttpContext context)
        => context.Request.Cookies[SessionCookieName];
}
