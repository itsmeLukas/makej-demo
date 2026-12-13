using Makej.Api.Models;

namespace Makej.Api.Tests.Models;

public class JobTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateJob_WhenNameIsInvalid_ThrowsArgumentException(string? name)
    {
        // Act & Assert
        var exception = Assert.Throws<ArgumentException>(() => new Job(name!));
        Assert.Equal("name", exception.ParamName);
    }
}
