using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using Makej.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Makej.Api.Tests.Infrastructure;

public class MakejWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString;
    private readonly TimeProvider? _timeProvider;

    public MakejWebApplicationFactory(string connectionString, TimeProvider? timeProvider = null)
    {
        _connectionString = connectionString;
        _timeProvider = timeProvider;
    }
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        if (_timeProvider is { } timeProvider)
        {
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(timeProvider);
            });
        }
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.ConfigureHostConfiguration(config =>
        {
            config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:PostgresConnection"] = _connectionString
                });
        });

        var host = base.CreateHost(builder);

        try
        {
            using var scope = host.Services.CreateScope();

            var dbContext = scope.ServiceProvider
                .GetRequiredService<MakejDbContext>();

            if (dbContext.Database.GetConnectionString() != _connectionString)
            {
                throw new InvalidOperationException(
                    "The application is not using the expected test database.");
            }

            return host;
        }
        catch
        {
            host.Dispose();
            throw;
        }
    }
}
