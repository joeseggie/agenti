using EastSeat.Agenti.Web.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace EastSeat.Agenti.IntegrationTests.Infrastructure;

/// <summary>
/// Database fixture for integration tests using Testcontainers.
/// Provides a real PostgreSQL instance for testing.
/// </summary>
public class DatabaseFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;

    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        // Credentials for ephemeral test container - not persisted
        var testPassword = Environment.GetEnvironmentVariable("TEST_DB_PASSWORD") ?? "test_container_pwd_" + Guid.NewGuid().ToString("N")[..8];
        
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("agenti_test")
            .WithUsername("testuser")
            .WithPassword(testPassword)
            .WithCleanUp(true)
            .Build();

        await _container.StartAsync();
        var connectionString = _container.GetConnectionString();
        if (string.Equals(
                Environment.GetEnvironmentVariable("TESTCONTAINERS_PODMAN_USE_CONTAINER_IP"),
                "true",
                StringComparison.OrdinalIgnoreCase))
        {
            var connectionStringBuilder = new NpgsqlConnectionStringBuilder(connectionString)
            {
                Host = _container.IpAddress,
                Port = 5432
            };
            connectionString = connectionStringBuilder.ConnectionString;
        }

        ConnectionString = connectionString;

        // Run migrations
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        using var context = new ApplicationDbContext(options);
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (_container != null)
        {
            await _container.DisposeAsync();
        }
    }

    public ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        return new ApplicationDbContext(options);
    }
}
