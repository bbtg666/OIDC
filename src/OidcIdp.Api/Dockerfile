FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS base
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY ["src/OidcIdp.Api/OidcIdp.Api.csproj", "src/OidcIdp.Api/"]
COPY ["src/OidcIdp.Domain/OidcIdp.Domain.csproj", "src/OidcIdp.Domain/"]
COPY ["src/OidcIdp.Infrastructure/OidcIdp.Infrastructure.csproj", "src/OidcIdp.Infrastructure/"]
RUN dotnet restore "src/OidcIdp.Api/OidcIdp.Api.csproj"
COPY . .
WORKDIR "/src/src/OidcIdp.Api"
RUN dotnet build "OidcIdp.Api.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "OidcIdp.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "OidcIdp.Api.dll"]
