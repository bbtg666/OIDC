# Tech Stack

## Language & Runtime
- Language: C# 12
- Runtime: .NET 9 (ASP.NET Core) — projects target `net9.0`

## Frameworks & Libraries

### Web
- **ASP.NET Core Web API** — JSON API endpoints
- **ASP.NET Core Razor Pages** — Server-side UI (Login page, Account dashboard)
- **Tailwind CSS** (CDN) — UI styling, dark theme

### Data
- **Entity Framework Core 8** (`Microsoft.EntityFrameworkCore` 8.x)
- **Npgsql.EntityFrameworkCore.PostgreSQL** 8.x — PostgreSQL driver
- **StackExchange.Redis** 2.x — Redis client

### Security / JWT
- **Microsoft.IdentityModel.Tokens** 7.x
- **System.IdentityModel.Tokens.Jwt** 7.x
- **BCrypt.Net-Next** 4.x — password hashing

### Other
- **Microsoft.AspNetCore.OpenApi** 8.x
- **Microsoft.AspNetCore.RateLimiting** — sliding window rate limiter (built-in .NET 7+)
- **System.Net.Mail** (built-in) — gửi email qua SMTP cho password reset

## Testing
- **Unit testing**: xUnit 2.9.x
- **Property-based testing**: FsCheck 3.x + FsCheck.Xunit 3.x
- **Mocking**: Moq 4.20.x
- **In-memory DB**: Microsoft.EntityFrameworkCore.InMemory 8.x
- **Integration testing**: Microsoft.AspNetCore.Mvc.Testing 9.x
- **Containers for tests**: Testcontainers.PostgreSql 3.x + Testcontainers.Redis 3.x
- **Coverage**: coverlet.collector 6.x

## Infrastructure
- **Database**: PostgreSQL 16
- **Cache / Session Store**: Redis 7
- **Container**: Docker + Docker Compose

## Package Manager
- `dotnet` CLI / NuGet

## Common Commands

```bash
# Build the solution
dotnet build OidcIdp.sln

# Run all unit tests
dotnet test tests/OidcIdp.UnitTests

# Run integration tests (requires Docker)
dotnet test tests/OidcIdp.IntegrationTests

# Start infrastructure (PostgreSQL + Redis)
docker compose up postgres redis -d

# Start full stack
docker compose up --build

# Install EF CLI tool (one-time)
dotnet tool install --global dotnet-ef

# Add EF Core migration
dotnet ef migrations add <MigrationName> \
  --project src/OidcIdp.Infrastructure \
  --startup-project src/OidcIdp.Api \
  --output-dir Data/Migrations

# Apply migrations to database
dotnet ef database update \
  --project src/OidcIdp.Infrastructure \
  --startup-project src/OidcIdp.Api

# Run API locally on specific port
dotnet run --project src/OidcIdp.Api --urls "http://localhost:5100"

# Seed test data (dev only)
curl http://localhost:5100/dev/seed
```
