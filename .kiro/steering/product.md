# Product

## What It Does

OIDC Identity Provider (IdP) là nền tảng xác thực tập trung cho phép các ứng dụng client (Relying Parties) sử dụng chung một điểm đăng nhập duy nhất thông qua giao thức OpenID Connect (OIDC) — một lớp nhận dạng xây dựng trên nền OAuth 2.0.

## Who It's For

- **Developers** xây dựng web app, SPA, mobile app cần xác thực người dùng
- **System administrators** cần quản lý danh tính tập trung và audit logging
- **End users** muốn đăng nhập một lần, dùng nhiều ứng dụng (SSO)

## Key Features

### Authentication & SSO
- **Single Sign-On (SSO)**: Đăng nhập một lần, truy cập nhiều ứng dụng không cần đăng nhập lại
- **Login Portal (Pre-authentication)**: User có thể vào thẳng `/Login` để đăng nhập trước, sau đó các app tự nhận session
- **Authorization Code Flow + PKCE**: Luồng token an toàn theo RFC 7636
- **Session Management**: Session cookie HttpOnly, TTL 8 giờ, lưu Redis

### UI Pages (Razor Pages)
- **`/Login`**: Trang đăng nhập với Tailwind CSS — hỗ trợ cả 2 mode:
  - **Direct login**: Vào thẳng không cần params OIDC → redirect về `/Profile`
  - **OIDC flow**: Được redirect từ app → hiển thị tên app → redirect về app sau login
- **`/Profile`**: Trang thông tin cá nhân — cập nhật given_name, family_name, picture_url; xem session info và roles; đăng xuất
- **`/Register`**: Đăng ký tài khoản mới (username, email, password, tên)
- **`/ForgotPassword`**: Nhập email nhận link reset mật khẩu
- **`/ResetPassword`**: Đặt mật khẩu mới từ link email (TTL 1 giờ)
- **`/Admin/Users`**: Quản lý tất cả users — toggle active, assign roles, admin reset password (chỉ admin)
- **`/Admin/Clients`**: Quản lý clients — edit scopes, redirect_uris, toggle active (chỉ admin)

### Token Management
- JWT Access Token (RS256, TTL 3600s)
- ID Token (RS256, claims: iss, sub, aud, exp, iat, nonce)
- Refresh Token (opaque, lưu Redis, rotation khi dùng)
- Token Revocation (RFC 7009, cascade revoke)

### Client Management
- Dynamic Client Registration (RFC 7591)
- Hỗ trợ `confidential` (server-side) và `public` (SPA/mobile) clients
- Redirect URI whitelist

### Security
- Account lockout sau 5 lần đăng nhập sai trong 10 phút (khóa 15 phút)
- Rate limiting (sliding window, 100 req/60s per IP)
- HTTPS/HSTS enforcement
- PKCE bắt buộc cho public clients
- CSRF protection qua `state` parameter
- Audit logging cho tất cả sự kiện bảo mật
- RBAC (Role-Based Access Control) với bảng `roles` và `user_roles`
- Password reset token hash SHA256, TTL 1 giờ, one-time use

### Standards Compliance
- OpenID Connect Core 1.0
- OAuth 2.0 (RFC 6749)
- PKCE (RFC 7636)
- Token Revocation (RFC 7009)
- Dynamic Client Registration (RFC 7591)
- OIDC Discovery (RFC 8414)

## Domain Terminology

- **IdP**: Hệ thống này — nhà cung cấp danh tính trung tâm
- **RP (Relying Party)**: Ứng dụng client đã đăng ký với IdP
- **End_User**: Người dùng cuối đang đăng nhập
- **Authorization Code**: Mã ngắn hạn đổi lấy tokens (TTL 10 phút, one-time use)
- **Access Token**: JWT ngắn hạn cho API access (TTL 3600s)
- **Refresh Token**: Token dài hạn để lấy access token mới (TTL 30 ngày, rotation)
- **ID Token**: JWT chứa thông tin nhận dạng user (RS256)
- **PKCE**: Proof Key for Code Exchange — ngăn chặn authorization code interception
- **Scope**: Phạm vi quyền (`openid`, `profile`, `email`, `offline_access`)
- **SSO Session**: Session cookie lưu trạng thái đăng nhập tại IdP (TTL 8 giờ)
