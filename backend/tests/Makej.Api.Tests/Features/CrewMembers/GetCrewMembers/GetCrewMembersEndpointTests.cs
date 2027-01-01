using System.Net;
using System.Net.Http.Json;
using Makej.Api.Features.CrewMembers.GetCrewMembers;
using Makej.Api.Models;
using Makej.Api.Tests.Infrastructure;

namespace Makej.Api.Tests.Features.CrewMembers.GetCrewMembers;

public class GetCrewMembersEndpointTests : IClassFixture<PostgreSqlFixture>
{
    private readonly PostgreSqlFixture _fixture;

    public GetCrewMembersEndpointTests(PostgreSqlFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task GetCrewMembers_ReturnsMembersOrderedByNameThenId()
    {
        await using var db = _fixture.CreateDbContext();
        var members = new[]
        {
            new CrewMember("Zeta", "Z"),
            new CrewMember("Alpha"),
            new CrewMember("Alpha", "A")
        };
        db.CrewMembers.AddRange(members);
        await db.SaveChangesAsync();

        using var factory = new MakejWebApplicationFactory(_fixture.ConnectionString);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);
        using var response = await client.GetAsync("/api/crew-members");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<List<GetCrewMembersResponse>>();
        Assert.NotNull(result);
        var expected = members.OrderBy(m => m.Name).ThenBy(m => m.Id)
            .Select(m => new GetCrewMembersResponse(m.Id, m.Name, m.Nickname));
        Assert.Equal(expected, result);
    }
}
