using Makej.Api.Data;
using Makej.Api.Data.Interceptors;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace Makej.Api.Tests.Infrastructure;

public class PostgreSqlFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container =
        new PostgreSqlBuilder("postgres:17.11")
            .WithDatabase("makej_test")
            .WithUsername("test_user")
            .WithPassword("test_password")
            .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async Task DisposeAsync()
    {
        await _container.DisposeAsync();
    }

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await MigrateAsync();
    }

    public MakejDbContext CreateDbContext(TimeProvider? timeProvider = null)
    {
        var connectionString = ConnectionString;

        var options = new DbContextOptionsBuilder<MakejDbContext>()
            .UseNpgsql(connectionString)
            .AddInterceptors(new AuditingInterceptor(timeProvider ?? TimeProvider.System))
            .Options;

        return new MakejDbContext(options);
    }

    private async Task MigrateAsync()
    {
        await using var context = CreateDbContext();
        await context.Database.MigrateAsync();
    }
}