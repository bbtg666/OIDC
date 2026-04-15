# Tài Liệu Yêu Cầu: User Consent Screen

## Giới Thiệu

Feature này triển khai luồng **User Consent Screen** cho OIDC Identity Provider, tương tự Google OAuth consent screen. Khi một ứng dụng bên ngoài (third-party) sử dụng OIDC/OAuth2 để xác thực, người dùng phải được hiển thị màn hình xin cấp phép liệt kê các quyền mà ứng dụng đó yêu cầu. Người dùng có thể chấp nhận hoặc từ chối.

Đối với các ứng dụng "first-party" (nội bộ, được đánh dấu `require_consent = false`), không cần hiển thị consent screen — flow đăng nhập diễn ra trực tiếp như hiện tại.

Feature này mở rộng hệ thống hiện có: bảng `consents`, `IConsentService`, và `ConsentService` đã tồn tại. Cần bổ sung cột `require_consent` vào bảng `clients`, tạo Razor Page `/Consent`, và tích hợp vào Login flow.

## Bảng Thuật Ngữ

- **Consent_Screen**: Màn hình hiển thị cho End_User để xác nhận quyền truy cập mà Third_Party_Client yêu cầu.
- **Third_Party_Client**: Client có `require_consent = true` — ứng dụng bên ngoài cần xin phép người dùng.
- **First_Party_Client**: Client có `require_consent = false` — ứng dụng nội bộ, bỏ qua consent screen.
- **Consent_Service**: Service kiểm tra và lưu trữ quyết định đồng ý của End_User (`IConsentService` / `ConsentService`).
- **Login_Flow**: Luồng xử lý sau khi End_User xác thực thành công tại `/Login`.
- **Scope_Description**: Mô tả thân thiện với người dùng cho từng scope (ví dụ: `profile` → "Xem thông tin cá nhân").
- **Incremental_Consent**: Cơ chế chỉ hỏi consent cho các scope mới chưa được đồng ý trước đó.
- **Consent_Page**: Razor Page tại `/Consent` hiển thị Consent_Screen.
- **Authorization_Server**: Thành phần xử lý luồng OAuth 2.0 / OIDC, cấp phát Authorization Code.
- **Client_Registry**: Thành phần lưu trữ và quản lý thông tin các client đã đăng ký.
- **Admin_UI**: Trang quản trị tại `/Admin/Clients` cho phép Admin cấu hình `require_consent`.

---

## Yêu Cầu

### Yêu Cầu 1: Cột `require_consent` trên Bảng `clients`

**User Story:** Là một Admin, tôi muốn đánh dấu từng client là first-party hoặc third-party, để hệ thống biết khi nào cần hiển thị consent screen.

#### Tiêu Chí Chấp Nhận

1. THE Client_Registry SHALL lưu trữ cờ `require_consent` (boolean) cho mỗi client trong bảng `clients`.
2. WHEN một client mới được tạo mà không chỉ định `require_consent`, THE Client_Registry SHALL mặc định `require_consent = true`.
3. THE Client_Registry SHALL cho phép Admin cập nhật `require_consent` cho client hiện có thông qua Admin_UI.
4. WHEN Admin đọc thông tin client, THE Client_Registry SHALL trả về giá trị `require_consent` hiện tại của client đó.

---

### Yêu Cầu 2: Tích Hợp Consent Check vào Login Flow

**User Story:** Là một End_User đăng nhập qua ứng dụng third-party, tôi muốn được thông báo về quyền truy cập mà ứng dụng yêu cầu trước khi đồng ý, để tôi có thể kiểm soát dữ liệu cá nhân của mình.

#### Tiêu Chí Chấp Nhận

1. WHEN End_User xác thực thành công trong OIDC flow và client có `require_consent = true`, THE Login_Flow SHALL kiểm tra Consent_Service trước khi cấp phát Authorization Code.
2. WHEN Consent_Service trả về `RequiresConsent = true`, THE Login_Flow SHALL redirect End_User đến `/Consent` thay vì cấp phát Authorization Code ngay.
3. WHEN End_User xác thực thành công và client có `require_consent = false`, THE Login_Flow SHALL cấp phát Authorization Code ngay lập tức mà không redirect đến `/Consent`.
4. WHEN End_User xác thực thành công và Consent_Service trả về `RequiresConsent = false` (đã đồng ý đủ scopes), THE Login_Flow SHALL cấp phát Authorization Code ngay lập tức mà không hiển thị lại Consent_Screen.
5. WHEN Login_Flow redirect đến `/Consent`, THE Login_Flow SHALL truyền đầy đủ thông tin OIDC context (client_id, redirect_uri, scope, state, nonce, code_challenge, code_challenge_method, user_id) qua session hoặc encrypted query parameter để Consent_Page có thể tiếp tục flow.

---

### Yêu Cầu 3: Razor Page `/Consent`

**User Story:** Là một End_User, tôi muốn thấy rõ ứng dụng nào đang yêu cầu quyền gì, để tôi có thể đưa ra quyết định có chủ đích.

#### Tiêu Chí Chấp Nhận

1. THE Consent_Page SHALL hiển thị tên ứng dụng (`client_name`) đang yêu cầu quyền truy cập.
2. THE Consent_Page SHALL hiển thị danh sách các scope đang được yêu cầu kèm mô tả thân thiện (Scope_Description) cho từng scope.
3. THE Consent_Page SHALL chỉ hiển thị các scope chưa được đồng ý (incremental consent — chỉ scope mới).
4. THE Consent_Page SHALL cung cấp nút "Cho phép" (Allow) và nút "Từ chối" (Deny) rõ ràng.
5. IF End_User truy cập `/Consent` mà không có OIDC context hợp lệ trong session, THEN THE Consent_Page SHALL redirect về `/Login`.
6. IF End_User truy cập `/Consent` mà không có session đăng nhập hợp lệ, THEN THE Consent_Page SHALL redirect về `/Login`.
7. THE Consent_Page SHALL hiển thị logo của client nếu có (`logo_uri`), hoặc hiển thị icon mặc định nếu không có.

---

### Yêu Cầu 4: Xử Lý Khi End_User Đồng Ý

**User Story:** Là một End_User, khi tôi nhấn "Cho phép" trên Consent_Screen, tôi muốn được chuyển về ứng dụng ngay lập tức với quyền truy cập đã được cấp.

#### Tiêu Chí Chấp Nhận

1. WHEN End_User nhấn "Cho phép" trên Consent_Page, THE Consent_Page SHALL gọi `Consent_Service.SaveConsentAsync` để lưu quyết định đồng ý vào bảng `consents`.
2. WHEN Consent_Service lưu thành công, THE Consent_Page SHALL gọi `Authorization_Server.IssueAuthorizationCodeAsync` để cấp phát Authorization Code.
3. WHEN Authorization Code được cấp phát, THE Consent_Page SHALL redirect End_User về `redirect_uri?code=<code>&state=<state>`.
4. WHEN End_User đồng ý, THE Consent_Service SHALL lưu tất cả scopes đã được đồng ý (bao gồm cả scopes đã đồng ý trước đó) vào bảng `consents` với `granted_at` được cập nhật.
5. FOR ALL lần đăng nhập tiếp theo với cùng client và cùng tập scopes, THE Consent_Service SHALL trả về `RequiresConsent = false` sau khi đã lưu consent.

---

### Yêu Cầu 5: Xử Lý Khi End_User Từ Chối

**User Story:** Là một End_User, khi tôi nhấn "Từ chối" trên Consent_Screen, tôi muốn ứng dụng nhận được thông báo lỗi phù hợp và không có quyền nào được cấp.

#### Tiêu Chí Chấp Nhận

1. WHEN End_User nhấn "Từ chối" trên Consent_Page, THE Authorization_Server SHALL redirect về `redirect_uri?error=access_denied&error_description=User+denied+access`.
2. IF End_User từ chối, THEN THE Authorization_Server SHALL không cấp phát Authorization Code.
3. IF End_User từ chối, THEN THE Consent_Service SHALL không lưu bất kỳ consent record nào vào bảng `consents`.
4. WHEN End_User từ chối, THE Authorization_Server SHALL bao gồm tham số `state` trong redirect URL nếu `state` có trong OIDC context ban đầu.

---

### Yêu Cầu 6: Incremental Consent

**User Story:** Là một End_User đã từng đồng ý với một ứng dụng, tôi không muốn bị hỏi lại về các quyền đã đồng ý trước đó, chỉ hỏi về quyền mới.

#### Tiêu Chí Chấp Nhận

1. WHEN End_User đã đồng ý với tập scopes A cho một client, và client yêu cầu tập scopes B (B ⊃ A), THE Consent_Service SHALL trả về `ScopesRequiringConsent = B \ A` (chỉ các scope mới).
2. WHEN Consent_Service trả về `ScopesRequiringConsent` không rỗng, THE Consent_Page SHALL chỉ hiển thị các scope trong `ScopesRequiringConsent`.
3. WHEN End_User đồng ý với các scope mới, THE Consent_Service SHALL cập nhật consent record để bao gồm cả scopes cũ lẫn scopes mới.
4. WHEN End_User đã đồng ý với tất cả scopes được yêu cầu, THE Login_Flow SHALL cấp phát Authorization Code ngay mà không hiển thị Consent_Screen.

---

### Yêu Cầu 7: Scope Descriptions

**User Story:** Là một End_User, tôi muốn thấy mô tả rõ ràng bằng tiếng Việt cho từng quyền được yêu cầu, để tôi hiểu ứng dụng sẽ làm gì với dữ liệu của mình.

#### Tiêu Chí Chấp Nhận

1. THE Consent_Page SHALL hiển thị Scope_Description thân thiện cho các scope chuẩn: `openid` → "Xác minh danh tính của bạn", `profile` → "Xem thông tin cá nhân (tên, ảnh đại diện)", `email` → "Xem địa chỉ email của bạn", `offline_access` → "Duy trì quyền truy cập khi bạn không online".
2. WHERE scope không có Scope_Description được định nghĩa sẵn, THE Consent_Page SHALL hiển thị tên scope gốc.

---

### Yêu Cầu 8: Admin UI — Quản Lý `require_consent`

**User Story:** Là một Admin, tôi muốn dễ dàng bật/tắt consent screen cho từng client từ trang quản trị.

#### Tiêu Chí Chấp Nhận

1. THE Admin_UI SHALL hiển thị trạng thái `require_consent` (toggle on/off) cho mỗi client trong danh sách tại `/Admin/Clients`.
2. WHEN Admin thay đổi trạng thái `require_consent` của một client, THE Admin_UI SHALL lưu thay đổi ngay lập tức và hiển thị thông báo thành công.
3. THE Admin_UI SHALL hiển thị nhãn rõ ràng: "First-party (không cần consent)" khi `require_consent = false` và "Third-party (cần consent)" khi `require_consent = true`.

---

### Yêu Cầu 9: Bảo Mật và Audit

**User Story:** Là một Admin hệ thống, tôi muốn mọi quyết định consent đều được ghi lại, để có thể audit và phát hiện hành vi bất thường.

#### Tiêu Chí Chấp Nhận

1. WHEN End_User đồng ý trên Consent_Screen, THE IdP SHALL ghi audit log với `event_type = "consent_granted"` kèm `user_id`, `client_id`, và danh sách scopes được đồng ý.
2. WHEN End_User từ chối trên Consent_Screen, THE IdP SHALL ghi audit log với `event_type = "consent_denied"` kèm `user_id` và `client_id`.
3. THE Consent_Page SHALL bảo vệ OIDC context khỏi bị giả mạo — context phải được liên kết với session của End_User hiện tại.
4. IF OIDC context trong session không khớp với session của End_User hiện tại, THEN THE Consent_Page SHALL từ chối xử lý và redirect về `/Login`.
