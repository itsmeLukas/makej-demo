using System.Net;
using System.Net.Http.Json;
using Makej.Api.Tests.Infrastructure;

namespace Makej.Api.Tests.Features.Health;

public class HealthEndpointTest : IClassFixture<PostgreSqlFixture>, IDisposable
{
    //Method_Scenario_ExpectedResult
    private readonly HttpClient _client;
    private readonly MakejWebApplicationFactory _factory;

    public HealthEndpointTest(PostgreSqlFixture fixture)
    {
        _factory = new MakejWebApplicationFactory(fixture.ConnectionString);
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task GetHealth_WhenCalled_ReturnsOk()
    {
        //Act
        var httpResponse = await _client.GetAsync("/api/health");

        //Assert
        Assert.Equal(HttpStatusCode.OK, httpResponse.StatusCode);
    }

    [Fact]
    public async Task GetHealth_WhenCalled_ReturnsExpectedContent()
    {
        var httpResponse = await _client.GetAsync("/api/health");

        // Assert
        httpResponse.EnsureSuccessStatusCode();

        var content = await httpResponse.Content.ReadFromJsonAsync<HealthResponse>();

        Assert.NotNull(content);
        Assert.Equal("healthy", content.Status);
        Assert.Equal("Makej Api", content.Service);
    }

}
