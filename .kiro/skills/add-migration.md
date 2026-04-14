# Skill: Add EF Core Migration

Dùng khi: "thêm migration", "tạo migration mới", "cập nhật DB schema"

## Điều Kiện Tiên Quyết

```bash
# Cài EF CLI (chỉ cần 1 lần)
dotnet tool install --global dotnet-ef
export PATH="$PATH:$HOME/.dotnet/tools"

# PostgreSQL phải đang chạy
docker compose up postgres -d
```

## Tạo Migration Mới

```bash
dotnet ef migrations add <MigrationName> \
  --project src/OidcIdp.Infrastructure \
  --startup-project src/OidcIdp.Api \
  --output-dir Data/Migrations
```

Naming convention cho `<MigrationName>`:
- `InitialCreate` — migration đầu tiên
- `Add<TableName>Table` — thêm bảng mới
- `Add<ColumnName>To<TableName>` — thêm cột
- `Remove<ColumnName>From<TableName>` — xóa cột
- `Add<IndexName>Index` — thêm index

## Apply Migration

```bash
dotnet ef database update \
  --project src/OidcIdp.Infrastructure \
  --startup-project src/OidcIdp.Api
```

## Kiểm Tra Migration

```bash
# Xem danh sách migrations
dotnet ef migrations list \
  --project src/OidcIdp.Infrastructure \
  --startup-project src/OidcIdp.Api

# Xem SQL sẽ được chạy (không apply)
dotnet ef migrations script \
  --project src/OidcIdp.Infrastructure \
  --startup-project src/OidcIdp.Api
```

## Rollback Migration

```bash
# Rollback về migration trước
dotnet ef database update <PreviousMigrationName> \
  --project src/OidcIdp.Infrastructure \
  --startup-project src/OidcIdp.Api

# Xóa migration chưa apply
dotnet ef migrations remove \
  --project src/OidcIdp.Infrastructure \
  --startup-project src/OidcIdp.Api
```

## Sau Khi Tạo Migration

1. Kiểm tra file migration được tạo trong `src/OidcIdp.Infrastructure/Data/Migrations/`
2. Review SQL trong `Up()` và `Down()` methods
3. Cập nhật `DatabaseSeeder.cs` nếu cần seed data mới
4. Cập nhật integration tests nếu schema thay đổi ảnh hưởng đến tests

## Checklist
- [ ] Migration name mô tả đúng thay đổi
- [ ] File migration được tạo với `Up()` và `Down()` đúng
- [ ] `dotnet ef database update` chạy thành công
- [ ] DatabaseSeeder cập nhật nếu cần
- [ ] Integration tests vẫn pass sau migration
