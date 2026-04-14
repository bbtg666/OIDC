# Documentation Update Policy

## Quy Tắc Bắt Buộc

**Khi thay đổi business logic hoặc cấu hình project, PHẢI cập nhật các file tài liệu liên quan.**

---

## Bảng Mapping: Thay Đổi → File Cần Cập Nhật

| Loại thay đổi | Files cần cập nhật |
|---|---|
| Thêm/sửa API endpoint | `INTEGRATION.md` (endpoint table, examples) |
| Thêm/sửa Razor Page (URL mới) | `RUNNING.md` (UI Pages table), `INTEGRATION.md` nếu liên quan OIDC |
| Thay đổi cách chạy project | `RUNNING.md` (setup steps, commands) |
| Thêm/sửa environment variable hoặc config key | `RUNNING.md` (Configuration section) |
| Thêm/sửa scope OIDC | `INTEGRATION.md` (Scopes và Claims table) |
| Thêm/sửa client type hoặc flow | `INTEGRATION.md` (Client Types, Flow sections) |
| Thay đổi tech stack (package mới, version) | `.kiro/steering/tech.md` |
| Thêm/sửa business requirement | `.kiro/specs/oidc-identity-provider/requirements.md` |
| Thay đổi architecture hoặc design | `.kiro/specs/oidc-identity-provider/design.md` |
| Thêm/sửa test data (seed users/clients) | `RUNNING.md` (Test Data section) |
| Thêm/sửa Docker config | `RUNNING.md` (Docker section) |
| Thêm/sửa error codes | `INTEGRATION.md` (Error Handling table) |

---

## Checklist Trước Khi Hoàn Thành Task

- [ ] Xác định loại thay đổi theo bảng trên
- [ ] Cập nhật tất cả file MD liên quan
- [ ] Đảm bảo examples trong MD vẫn chính xác với code mới
- [ ] Không để MD bị stale (mô tả behavior cũ đã bị thay đổi)

---

## Ví Dụ

### Thêm endpoint mới `GET /oauth2/introspect`
Phải cập nhật:
1. `INTEGRATION.md` — thêm vào bảng endpoints, thêm ví dụ curl
2. `.kiro/specs/oidc-identity-provider/requirements.md` — nếu đây là requirement mới
3. `.kiro/specs/oidc-identity-provider/design.md` — nếu thay đổi architecture

### Thêm scope mới `phone`
Phải cập nhật:
1. `INTEGRATION.md` — thêm vào bảng Scopes và Claims
2. `.kiro/specs/oidc-identity-provider/requirements.md` — thêm requirement

### Thay đổi port mặc định từ 5100 → 5200
Phải cập nhật:
1. `RUNNING.md` — tất cả URL examples
2. `INTEGRATION.md` — Base URL section
