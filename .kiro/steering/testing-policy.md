# Testing Policy

## Quy Tắc Bắt Buộc

**Bất kỳ khi nào thêm mới, sửa đổi, hoặc xóa code — phải cập nhật tests tương ứng.**

Không được hoàn thành một task mà không có tests đi kèm.

---

## Khi Thêm Mới

| Thêm gì | Phải có |
|---|---|
| Service method mới | Unit test cho method đó (happy path + error cases) |
| Razor Page mới | Unit test cho PageModel (GET + POST handlers) |
| API endpoint mới | Integration test gọi endpoint đó |
| Entity / DB table mới | Unit test cho repository/service dùng entity đó |
| Interface mới | Mock trong tests hiện có nếu cần |
| Business rule mới | Property test (FsCheck) nếu rule có tính tổng quát |

## Khi Sửa Đổi

| Sửa gì | Phải làm |
|---|---|
| Thay đổi logic service | Cập nhật unit test phản ánh behavior mới |
| Thay đổi API response format | Cập nhật integration test assert đúng format mới |
| Thay đổi DB schema | Cập nhật seeder + migration test nếu có |
| Thay đổi redirect flow (UI) | Cập nhật integration test kiểm tra redirect URL |
| Thay đổi error message | Cập nhật unit test assert đúng message mới |
| Rename method/class | Cập nhật tất cả test files tham chiếu đến tên cũ |

## Khi Xóa

- Xóa feature → xóa tests tương ứng (không để dead test code)
- Xóa method → kiểm tra không còn test nào gọi method đó

---

## Cấu Trúc Tests Trong Project Này

```
tests/
├── OidcIdp.UnitTests/
│   ├── <ServiceName>Tests.cs          # Unit tests cho service
│   ├── Properties/
│   │   └── <Feature>PropertyTests.cs  # FsCheck property tests
│   └── Helpers/
│       └── RedisTestHelper.cs         # Mock factories
└── OidcIdp.IntegrationTests/
    └── <FlowName>Tests.cs             # End-to-end flow tests (Testcontainers)
```

## Checklist Trước Khi Hoàn Thành Task

- [ ] Unit tests đã được viết/cập nhật cho logic mới
- [ ] Integration tests đã được viết/cập nhật nếu có endpoint hoặc flow mới
- [ ] `dotnet test tests/OidcIdp.UnitTests` pass
- [ ] Build không có lỗi (`dotnet build`)

## Ưu Tiên Test

1. **Unit tests** — luôn bắt buộc cho service logic
2. **Integration tests** — bắt buộc cho API endpoints và full flows
3. **Property tests (FsCheck)** — bắt buộc cho correctness properties (security, token, auth code)

## Không Được Phép

- Commit code mới mà không có test
- Để test cũ fail sau khi sửa code
- Bỏ qua test vì "sẽ làm sau"
- Viết test chỉ để pass mà không test đúng behavior
