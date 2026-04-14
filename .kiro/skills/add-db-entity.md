# Skill: Add New Database Entity

Dùng khi: "thêm bảng mới", "tạo entity X", "thêm DB table Y"

## Quy Trình

### 1. Tạo Entity Class
```
src/OidcIdp.Infrastructure/Data/Entities/<EntityName>Entity.cs
```

Cấu trúc chuẩn:
```csharp
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace OidcIdp.Infrastructure.Data.Entities;

[Table("table_name")]  // snake_case
public class <EntityName>Entity
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("column_name")]
    [MaxLength(255)]
    public string PropertyName { get; set; } = string.Empty;

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
```

### 2. Thêm DbSet vào OidcDbContext
```csharp
// src/OidcIdp.Infrastructure/Data/OidcDbContext.cs
public DbSet<<EntityName>Entity> <PluralName> => Set<<EntityName>Entity>();
```

### 3. Cấu hình trong OnModelCreating
```csharp
modelBuilder.Entity<<EntityName>Entity>(e =>
{
    e.HasIndex(x => x.UniqueField).IsUnique();
    // Thêm indexes, relationships, constraints
});
```

### 4. Tạo EF Core Migration
```bash
dotnet ef migrations add Add<EntityName>Table \
  --project src/OidcIdp.Infrastructure \
  --startup-project src/OidcIdp.Api \
  --output-dir Data/Migrations
```

### 5. Cập nhật DatabaseSeeder nếu cần seed data
```
src/OidcIdp.Infrastructure/Data/DatabaseSeeder.cs
```

### 6. Cập nhật Integration Tests
- Cập nhật `TestcontainersConfiguration` nếu cần
- Cập nhật `InitializeAsync` trong integration tests để seed data mới

### 7. Viết Unit Tests cho Service dùng Entity (BẮT BUỘC)
- Dùng `Microsoft.EntityFrameworkCore.InMemory` cho unit tests
- Test CRUD operations

## Naming Conventions
- Table name: `snake_case` (ví dụ: `user_roles`, `password_resets`)
- Column name: `snake_case`
- Entity class: `PascalCase` + suffix `Entity` (ví dụ: `UserRoleEntity`)
- DbSet property: `PascalCase` plural (ví dụ: `UserRoles`)

## Checklist
- [ ] Entity class tạo với đúng Table/Column attributes
- [ ] DbSet thêm vào OidcDbContext
- [ ] OnModelCreating cấu hình indexes/relationships
- [ ] Migration tạo thành công
- [ ] DatabaseSeeder cập nhật nếu cần
- [ ] Unit tests viết cho service dùng entity
- [ ] `dotnet ef database update` chạy thành công
