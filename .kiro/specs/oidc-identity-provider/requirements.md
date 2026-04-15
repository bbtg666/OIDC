# Tài Liệu Yêu Cầu

## Giới Thiệu

Hệ thống OIDC Identity Provider (IdP) là một nền tảng xác thực trung tâm, cho phép các ứng dụng client (Relying Parties) sử dụng chung một điểm đăng nhập duy nhất thông qua giao thức OpenID Connect (OIDC) — một lớp nhận dạng xây dựng trên nền OAuth 2.0. Hệ thống hỗ trợ Single Sign-On (SSO), quản lý phiên người dùng, cấp phát token, và quản lý vòng đời của các ứng dụng client đã đăng ký.

## Bảng Thuật Ngữ

- **IdP (Identity Provider)**: Hệ thống trung tâm chịu trách nhiệm xác thực người dùng và cấp phát token.
- **RP (Relying Party)**: Ứng dụng client đăng ký với IdP để sử dụng dịch vụ xác thực.
- **End_User**: Người dùng cuối thực hiện đăng nhập thông qua IdP.
- **Authorization_Server**: Thành phần của IdP xử lý luồng OAuth 2.0 / OIDC, cấp phát Authorization Code, Access Token, Refresh Token và ID Token.
- **Authorization_Code**: Mã tạm thời được cấp sau khi người dùng xác thực thành công, dùng để đổi lấy token.
- **Access_Token**: Token ngắn hạn cho phép RP truy cập tài nguyên được bảo vệ.
- **Refresh_Token**: Token dài hạn dùng để lấy Access Token mới mà không cần đăng nhập lại.
- **ID_Token**: JWT chứa thông tin nhận dạng của End_User, được cấp phát theo chuẩn OIDC.
- **JWKS (JSON Web Key Set)**: Tập hợp các khóa công khai dùng để xác minh chữ ký của token.
- **UserInfo_Endpoint**: Endpoint trả về thông tin profile của End_User đã xác thực.
- **Discovery_Endpoint**: Endpoint công khai trả về metadata cấu hình của IdP theo chuẩn OIDC Discovery.
- **Consent_Screen**: Màn hình hiển thị cho End_User để xác nhận quyền truy cập mà RP yêu cầu.
- **Scope**: Phạm vi quyền truy cập mà RP yêu cầu (ví dụ: `openid`, `profile`, `email`).
- **Claim**: Thông tin về End_User được nhúng trong ID_Token hoặc trả về từ UserInfo_Endpoint.
- **PKCE (Proof Key for Code Exchange)**: Cơ chế bảo mật bổ sung cho Authorization Code Flow.
- **Session_Manager**: Thành phần quản lý phiên đăng nhập của End_User tại IdP.
- **Client_Registry**: Thành phần lưu trữ và quản lý thông tin các RP đã đăng ký.
- **Token_Store**: Thành phần lưu trữ và quản lý vòng đời của các token đã cấp phát.
- **Credential_Validator**: Thành phần xác minh thông tin đăng nhập (username/password) của End_User.

---

## Yêu Cầu

### Yêu Cầu 1: Đăng Ký Ứng Dụng Client (Client Registration)

**User Story:** Là một nhà phát triển ứng dụng, tôi muốn đăng ký ứng dụng của mình với IdP, để ứng dụng có thể sử dụng dịch vụ xác thực OIDC.

#### Tiêu Chí Chấp Nhận

1. THE Client_Registry SHALL cấp phát một `client_id` duy nhất cho mỗi RP được đăng ký thành công.
2. THE Client_Registry SHALL cấp phát một `client_secret` ngẫu nhiên có độ dài tối thiểu 32 ký tự cho mỗi RP loại `confidential`.
3. WHEN một RP đăng ký với danh sách `redirect_uris`, THE Client_Registry SHALL lưu trữ và chỉ chấp nhận các URI nằm trong danh sách đã đăng ký.
4. IF một yêu cầu đăng ký thiếu trường bắt buộc (`redirect_uris`, `client_name`), THEN THE Client_Registry SHALL trả về lỗi `invalid_client_metadata` kèm mô tả trường bị thiếu.
5. THE Client_Registry SHALL hỗ trợ các loại ứng dụng: `confidential` (server-side) và `public` (SPA, mobile).
6. WHERE tính năng Dynamic Client Registration được bật, THE Client_Registry SHALL hỗ trợ đăng ký RP qua API theo chuẩn RFC 7591.

---

### Yêu Cầu 2: Xác Thực Người Dùng (End-User Authentication)

**User Story:** Là một End_User, tôi muốn đăng nhập một lần tại IdP, để có thể truy cập nhiều ứng dụng mà không cần đăng nhập lại.

#### Tiêu Chí Chấp Nhận

1. WHEN End_User gửi thông tin đăng nhập hợp lệ, THE Credential_Validator SHALL xác minh và trả về kết quả xác thực thành công trong vòng 500ms.
2. IF End_User gửi thông tin đăng nhập sai từ 5 lần trở lên trong vòng 10 phút, THEN THE Credential_Validator SHALL khóa tài khoản tạm thời trong 15 phút và trả về lỗi `account_locked`.
3. WHEN End_User xác thực thành công, THE Session_Manager SHALL tạo một phiên đăng nhập với thời gian tồn tại mặc định là 8 giờ.
4. WHILE End_User có phiên hợp lệ tại IdP, THE Session_Manager SHALL cho phép End_User truy cập các RP khác mà không cần xác thực lại (SSO).
5. THE IdP SHALL hỗ trợ xác thực bằng username/password.
6. WHERE tính năng Multi-Factor Authentication (MFA) được bật cho tài khoản, THE IdP SHALL yêu cầu End_User hoàn thành bước xác thực thứ hai trước khi cấp phát token.

---

### Yêu Cầu 3: Luồng Authorization Code với PKCE

**User Story:** Là một nhà phát triển ứng dụng, tôi muốn sử dụng Authorization Code Flow với PKCE, để ứng dụng có thể lấy token một cách an toàn.

#### Tiêu Chí Chấp Nhận

1. WHEN RP gửi Authorization Request hợp lệ với `response_type=code`, THE Authorization_Server SHALL chuyển hướng End_User đến trang đăng nhập.
2. WHEN End_User xác thực thành công, THE Authorization_Server SHALL cấp phát Authorization_Code có thời gian sống tối đa 10 phút và chỉ sử dụng được một lần.
3. WHEN RP gửi Token Request với Authorization_Code hợp lệ, THE Authorization_Server SHALL cấp phát Access_Token, ID_Token và (nếu scope có `offline_access`) Refresh_Token.
4. IF RP gửi Token Request với Authorization_Code đã được sử dụng, THEN THE Authorization_Server SHALL thu hồi toàn bộ token liên quan và trả về lỗi `invalid_grant`.
5. WHEN RP gửi Authorization Request kèm `code_challenge` theo chuẩn PKCE (RFC 7636), THE Authorization_Server SHALL yêu cầu `code_verifier` tương ứng tại bước Token Request.
6. IF `code_verifier` không khớp với `code_challenge` đã lưu, THEN THE Authorization_Server SHALL từ chối yêu cầu và trả về lỗi `invalid_grant`.
7. IF `redirect_uri` trong Token Request không khớp với `redirect_uri` trong Authorization Request, THEN THE Authorization_Server SHALL trả về lỗi `invalid_grant`.

---

### Yêu Cầu 4: Cấp Phát và Xác Minh Token

**User Story:** Là một nhà phát triển ứng dụng, tôi muốn nhận được các token chuẩn OIDC, để ứng dụng có thể xác minh danh tính người dùng và gọi API được bảo vệ.

#### Tiêu Chí Chấp Nhận

1. THE Authorization_Server SHALL cấp phát ID_Token dưới dạng JWT được ký bằng thuật toán RS256.
2. THE ID_Token SHALL chứa các claim bắt buộc: `iss`, `sub`, `aud`, `exp`, `iat`.
3. THE Authorization_Server SHALL cấp phát Access_Token có thời gian sống mặc định là 3600 giây.
4. WHEN RP gửi Refresh_Token hợp lệ đến Token Endpoint, THE Authorization_Server SHALL cấp phát Access_Token mới và Refresh_Token mới (token rotation).
5. IF Refresh_Token đã hết hạn hoặc bị thu hồi, THEN THE Authorization_Server SHALL trả về lỗi `invalid_grant`.
6. THE Authorization_Server SHALL công bố JWKS tại endpoint `/.well-known/jwks.json` để RP có thể xác minh chữ ký của token.
7. FOR ALL ID_Token được cấp phát, việc giải mã và xác minh chữ ký bằng JWKS SHALL cho ra payload hợp lệ (round-trip property).

---

### Yêu Cầu 5: UserInfo Endpoint

**User Story:** Là một nhà phát triển ứng dụng, tôi muốn lấy thông tin profile của người dùng từ IdP, để hiển thị thông tin cá nhân trong ứng dụng.

#### Tiêu Chí Chấp Nhận

1. WHEN RP gửi yêu cầu đến UserInfo_Endpoint kèm Access_Token hợp lệ trong header `Authorization: Bearer`, THE UserInfo_Endpoint SHALL trả về các claim tương ứng với scope đã được cấp phép.
2. IF Access_Token không hợp lệ hoặc đã hết hạn, THEN THE UserInfo_Endpoint SHALL trả về lỗi HTTP 401 với `WWW-Authenticate: Bearer error="invalid_token"`.
3. THE UserInfo_Endpoint SHALL trả về claim `sub` khớp với `sub` trong ID_Token đã cấp phát cho Access_Token đó.
4. WHERE scope `profile` được cấp phép, THE UserInfo_Endpoint SHALL trả về các claim: `name`, `given_name`, `family_name`, `picture`, `updated_at`.
5. WHERE scope `email` được cấp phép, THE UserInfo_Endpoint SHALL trả về các claim: `email`, `email_verified`.

---

### Yêu Cầu 6: Thu Hồi Token (Token Revocation)

**User Story:** Là một End_User, tôi muốn có thể đăng xuất và thu hồi quyền truy cập của ứng dụng, để bảo vệ tài khoản của mình.

#### Tiêu Chí Chấp Nhận

1. WHEN RP gửi yêu cầu thu hồi token hợp lệ đến Revocation Endpoint (RFC 7009), THE Token_Store SHALL đánh dấu token là đã thu hồi trong vòng 1 giây.
2. WHEN một Refresh_Token bị thu hồi, THE Token_Store SHALL thu hồi toàn bộ Access_Token được cấp phát từ Refresh_Token đó.
3. IF Access_Token đã bị thu hồi được sử dụng tại UserInfo_Endpoint, THEN THE UserInfo_Endpoint SHALL trả về lỗi HTTP 401.
4. WHEN End_User thực hiện đăng xuất toàn cục (Global Logout / Back-Channel Logout), THE Session_Manager SHALL vô hiệu hóa phiên IdP và thông báo đến tất cả RP đang có phiên hoạt động.

---

### Yêu Cầu 7: OIDC Discovery

**User Story:** Là một nhà phát triển ứng dụng, tôi muốn tự động khám phá cấu hình của IdP, để tích hợp mà không cần cấu hình thủ công từng endpoint.

#### Tiêu Chí Chấp Nhận

1. THE Discovery_Endpoint SHALL công bố metadata tại `/.well-known/openid-configuration` theo chuẩn OIDC Discovery (RFC 8414).
2. THE Discovery_Endpoint SHALL bao gồm các trường bắt buộc: `issuer`, `authorization_endpoint`, `token_endpoint`, `jwks_uri`, `response_types_supported`, `subject_types_supported`, `id_token_signing_alg_values_supported`.
3. THE Discovery_Endpoint SHALL trả về response với `Content-Type: application/json` và HTTP status 200.
4. FOR ALL cấu hình được công bố tại Discovery_Endpoint, các endpoint được liệt kê SHALL hoạt động và trả về response hợp lệ (consistency property).

---

### Yêu Cầu 8: Màn Hình Đồng Ý (Consent Screen)

**User Story:** Là một End_User, tôi muốn được thông báo về quyền truy cập mà ứng dụng yêu cầu, để tôi có thể quyết định có cho phép hay không.

#### Tiêu Chí Chấp Nhận

1. WHEN RP yêu cầu scope vượt quá `openid` và End_User chưa từng đồng ý với RP này, THE IdP SHALL hiển thị Consent_Screen liệt kê các quyền được yêu cầu trước khi cấp phát Authorization_Code.
2. IF End_User từ chối trên Consent_Screen, THEN THE Authorization_Server SHALL chuyển hướng về `redirect_uri` của RP kèm lỗi `access_denied`.
3. WHEN End_User đồng ý, THE IdP SHALL lưu lại quyết định đồng ý để không hiển thị lại Consent_Screen cho cùng RP và cùng scope trong các lần đăng nhập tiếp theo.
4. WHEN RP yêu cầu scope mới chưa được đồng ý trước đó, THE IdP SHALL hiển thị lại Consent_Screen chỉ với các scope mới.
5. WHEN một client được đánh dấu `require_consent = false` (first-party), THE IdP SHALL bỏ qua Consent_Screen và cấp phát Authorization_Code ngay sau khi xác thực thành công.
6. WHEN một client được đánh dấu `require_consent = true` (third-party, mặc định), THE IdP SHALL kiểm tra và hiển thị Consent_Screen theo các tiêu chí 1-4.
7. THE Admin SHALL có thể cấu hình `require_consent` cho từng client thông qua trang `/Admin/Clients`.

---

### Yêu Cầu 9: Bảo Mật và Kiểm Toán

**User Story:** Là một quản trị viên hệ thống, tôi muốn hệ thống ghi lại các sự kiện bảo mật quan trọng, để có thể phát hiện và điều tra các hành vi bất thường.

#### Tiêu Chí Chấp Nhận

1. THE IdP SHALL ghi lại audit log cho các sự kiện: đăng nhập thành công, đăng nhập thất bại, cấp phát token, thu hồi token, đăng xuất.
2. THE IdP SHALL bảo vệ tất cả các endpoint bằng HTTPS (TLS 1.2 trở lên).
3. WHEN một Authorization Request chứa tham số `state`, THE Authorization_Server SHALL trả về giá trị `state` không thay đổi trong response để RP có thể phòng chống CSRF.
4. THE Authorization_Server SHALL từ chối các Authorization Request có `redirect_uri` không khớp với danh sách đã đăng ký trong Client_Registry.
5. IF phát hiện nhiều yêu cầu bất thường từ cùng một IP trong khoảng thời gian ngắn, THEN THE IdP SHALL áp dụng rate limiting và trả về HTTP 429.


---

### Yêu Cầu 10: Login Portal (Pre-Authentication UI)

**User Story:** Là một End_User, tôi muốn có thể đăng nhập trực tiếp vào IdP mà không cần thông qua một ứng dụng cụ thể, để tôi có thể thiết lập phiên SSO trước khi truy cập các ứng dụng.

#### Tiêu Chí Chấp Nhận

1. THE IdP SHALL cung cấp trang đăng nhập UI tại `/Login` có thể truy cập trực tiếp mà không cần OIDC parameters.
2. WHEN End_User truy cập `/Login` không có OIDC parameters và đăng nhập thành công, THE IdP SHALL tạo SSO session và redirect về trang `/Account`.
3. WHEN End_User truy cập `/Login` với OIDC parameters (`client_id`, `redirect_uri`), THE IdP SHALL hiển thị tên ứng dụng đang yêu cầu và sau khi đăng nhập thành công SHALL redirect về `redirect_uri` với authorization code.
4. WHILE End_User có SSO session hợp lệ và truy cập `/Login` trực tiếp, THE IdP SHALL redirect về `/Account` mà không yêu cầu đăng nhập lại.
5. WHILE End_User có SSO session hợp lệ và một RP redirect về `/oauth2/authorize`, THE IdP SHALL issue authorization code và redirect về RP ngay lập tức mà không hiển thị trang đăng nhập.
6. THE `/Account` page SHALL hiển thị thông tin session hiện tại (User ID, Session ID, thời gian hết hạn, scopes) và cho phép đăng xuất toàn cục.


---

### Yêu Cầu 11: Trang Thông Tin Tài Khoản (Profile Page)

**User Story:** Là một End_User đăng nhập trực tiếp vào IdP, tôi muốn xem và cập nhật thông tin cá nhân của mình trên một trang được thiết kế đẹp.

#### Tiêu Chí Chấp Nhận

1. WHEN End_User đăng nhập thành công qua `/Login` (không có OIDC params), THE IdP SHALL redirect về `/Profile` thay vì `/Account`.
2. THE `/Profile` page SHALL hiển thị thông tin: `given_name`, `family_name`, `email`, `email_verified`, `picture_url`, `username`, ngày tạo tài khoản.
3. WHEN End_User cập nhật thông tin cá nhân (`given_name`, `family_name`, `picture_url`) và submit, THE IdP SHALL lưu thay đổi vào database và hiển thị thông báo thành công.
4. THE `/Profile` page SHALL hiển thị trạng thái session hiện tại (thời gian hết hạn, scopes) và nút đăng xuất toàn cục.
5. IF End_User không có session hợp lệ khi truy cập `/Profile`, THE IdP SHALL redirect về `/Login`.

---

### Yêu Cầu 12: Phân Quyền và Quản Lý Tài Khoản (RBAC + Admin)

**User Story:** Là một Admin, tôi muốn quản lý tất cả tài khoản người dùng và clients trong hệ thống.

#### Tiêu Chí Chấp Nhận

1. THE IdP SHALL hỗ trợ hệ thống phân quyền RBAC với bảng `roles` và `user_roles` riêng biệt.
2. THE IdP SHALL có role mặc định `admin` và `user`; user đầu tiên (hoặc được chỉ định) có role `admin`.
3. WHEN Admin truy cập `/Admin/Users`, THE IdP SHALL hiển thị danh sách tất cả users với thông tin: username, email, roles, trạng thái active/inactive.
4. THE Admin SHALL có thể thực hiện các thao tác: kích hoạt/vô hiệu hóa tài khoản (`is_active`), gán/xóa roles, reset mật khẩu thủ công.
5. WHEN Admin truy cập `/Admin/Clients`, THE IdP SHALL hiển thị danh sách tất cả registered clients với thông tin: client_id, client_name, type, allowed_scopes, redirect_uris, trạng thái.
6. THE Admin SHALL có thể thêm/sửa/xóa clients và chỉnh sửa `allowed_scopes`, `redirect_uris`, `is_active`.
7. IF End_User không có role `admin` cố truy cập `/Admin/*`, THE IdP SHALL trả về HTTP 403 và redirect về `/Profile`.

---

### Yêu Cầu 13: Đăng Ký Tài Khoản (Self-Registration)

**User Story:** Là một người dùng mới, tôi muốn tự đăng ký tài khoản trên IdP.

#### Tiêu Chí Chấp Nhận

1. THE IdP SHALL cung cấp trang đăng ký tại `/Register` với các trường: `username`, `email`, `password`, `confirm_password`, `given_name`, `family_name`.
2. WHEN End_User submit form đăng ký, THE IdP SHALL validate: username chưa tồn tại, email chưa tồn tại, password >= 8 ký tự, password và confirm_password khớp nhau.
3. IF validation thất bại, THE IdP SHALL hiển thị lỗi cụ thể cho từng trường ngay trên form.
4. WHEN đăng ký thành công, THE IdP SHALL hash password bằng BCrypt, lưu user với role `user` mặc định, và redirect về `/Login` với thông báo thành công.
5. THE `/Register` page SHALL có link quay về `/Login`.

---

### Yêu Cầu 14: Quên Mật Khẩu (Password Reset)

**User Story:** Là một End_User quên mật khẩu, tôi muốn đặt lại mật khẩu qua email.

#### Tiêu Chí Chấp Nhận

1. THE IdP SHALL cung cấp trang `/ForgotPassword` với form nhập email.
2. WHEN End_User nhập email hợp lệ và submit, THE IdP SHALL tạo một reset token ngẫu nhiên (>= 32 bytes), lưu vào bảng `password_resets` với TTL 1 giờ, và gửi email chứa link reset.
3. THE reset link SHALL có dạng: `/ResetPassword?token=<TOKEN>`.
4. IF email không tồn tại trong hệ thống, THE IdP SHALL vẫn hiển thị thông báo thành công (không lộ thông tin user tồn tại hay không — security best practice).
5. WHEN End_User truy cập link reset hợp lệ, THE IdP SHALL hiển thị form đặt mật khẩu mới với 2 trường: `new_password`, `confirm_password`.
6. WHEN End_User submit mật khẩu mới hợp lệ, THE IdP SHALL cập nhật password hash, xóa reset token, và redirect về `/Login` với thông báo thành công.
7. IF reset token đã hết hạn hoặc không tồn tại, THE IdP SHALL hiển thị thông báo lỗi và link quay về `/ForgotPassword`.
8. THE IdP SHALL hỗ trợ cấu hình SMTP qua `appsettings.json` (host, port, username, password, from address).
9. Admin SHALL có thể reset mật khẩu cho bất kỳ user nào trực tiếp từ trang `/Admin/Users` mà không cần gửi email.
