using Makej.Api.Models;

namespace Makej.Api.Tests.Models;

public class CrewMemberTests
{
    [Theory]
    [InlineData(" Peťa ", "Peťa")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void CreateCrewMember_TrimsNameAndNormalizesNickname(string? nickname, string? expected)
    {
        var member = new CrewMember(" Petr Novák ", nickname);

        Assert.NotEqual(Guid.Empty, member.Id);
        Assert.Equal("Petr Novák", member.Name);
        Assert.Equal(expected, member.Nickname);
    }

    [Fact]
    public void CreateCrewMember_WithInvalidNameOrNickname_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new CrewMember(" "));
        Assert.Throws<ArgumentException>(() => new CrewMember(new string('N', 101)));
        Assert.Throws<ArgumentException>(() => new CrewMember("Petr", new string('N', 51)));
    }
}
