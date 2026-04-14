# Admin Pages — Protection Approach

## Overview

Admin pages (`/Admin/Users`, `/Admin/Clients`) are protected by a **per-page guard** implemented as a private `GetAdminUserIdAsync()` helper method in each `PageModel` class.

This is a deliberate design choice: rather than a global filter or middleware, each page model owns its own authorization check, keeping the logic explicit and co-located with the page it protects.

## How It Works

Every handler (`OnGetAsync`, `OnPostXxxAsync`) in an admin page model calls `GetAdminUserIdAsync()` before doing any work:

```csharp
private async Task<Guid?> GetAdminUserIdAsync(CancellationToken ct)
{
    // 1. Read the session cookie
    var sessionId = Request.Cookies["oidc_session"];
    if (string.IsNullOrEmpty(sessionId)) return null;

    // 2. Validate the session is still active (Redis lookup)
    var session = await _sessionService.GetActiveSessionAsync(sessionId, ct);
    if (session == null) return null;

    // 3. Parse the userId from the session
    if (!Guid.TryParse(session.UserId, out var userId)) return null;

    // 4. Check the admin role via IUserService
    var isAdmin = await _userService.HasRoleAsync(userId, "admin", ct);
    if (!isAdmin) return null;

    return userId;
}
```

If the method returns `null` (no cookie, expired session, or non-admin user), the handler immediately redirects to `/Profile`:

```csharp
var adminId = await GetAdminUserIdAsync(ct);
if (adminId == null)
    return RedirectToPage("/Profile");
```

## Cookie Name

The session cookie name `"oidc_session"` is defined as a constant in `OidcIdp.Api.Helpers.SessionExtensions.SessionCookieName`. The page models read this cookie directly via `Request.Cookies`.

## Non-Admin Redirect

Non-admin users (including unauthenticated visitors) are redirected to `/Profile`. The `/Profile` page itself redirects unauthenticated users to `/Login`, so the full redirect chain for an unauthenticated visitor is:

```
/Admin/Users  →  /Profile  →  /Login
```

## Requirements

- **12.7** — Non-admin users attempting to access `/Admin/*` are redirected to `/Profile`.
- **12.3** — Admin pages display user/client data only after confirming the `admin` role via `IUserService.HasRoleAsync`.
