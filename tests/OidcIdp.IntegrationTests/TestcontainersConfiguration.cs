using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace OidcIdp.IntegrationTests;

/// <summary>
/// Configures Testcontainers to use the correct Docker endpoint on macOS Docker Desktop.
/// On macOS, Docker Desktop uses a non-standard socket path that Testcontainers may not
/// auto-detect. This class sets the endpoint explicitly if needed.
/// </summary>
public static class TestcontainersConfiguration
{
    private static readonly string[] SocketPaths =
    [
        $"{Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)}/.docker/run/docker.sock",
        "/var/run/docker.sock",
        "/tmp/docker.sock"
    ];

    private static string? GetDockerEndpoint()
    {
        // If DOCKER_HOST is set, use it
        var dockerHost = Environment.GetEnvironmentVariable("DOCKER_HOST");
        if (!string.IsNullOrEmpty(dockerHost))
            return dockerHost;

        // Try to find a working socket
        foreach (var socketPath in SocketPaths)
        {
            if (File.Exists(socketPath))
                return $"unix://{socketPath}";
        }

        return null;
    }

    /// <summary>
    /// Creates a PostgreSqlBuilder with the correct Docker endpoint.
    /// </summary>
    public static PostgreSqlBuilder CreatePostgresBuilder()
    {
        var builder = new PostgreSqlBuilder().WithImage("postgres:16");
        var endpoint = GetDockerEndpoint();
        return endpoint != null ? builder.WithDockerEndpoint(endpoint) : builder;
    }

    /// <summary>
    /// Creates a RedisBuilder with the correct Docker endpoint.
    /// </summary>
    public static RedisBuilder CreateRedisBuilder()
    {
        var builder = new RedisBuilder().WithImage("redis:7");
        var endpoint = GetDockerEndpoint();
        return endpoint != null ? builder.WithDockerEndpoint(endpoint) : builder;
    }
}
