using QuickRoute.Services;
using Xunit;

namespace QuickRoute.Tests;

public class Base62Tests
{
    [Theory]
    [InlineData(1, "1")]
    [InlineData(10, "A")]
    [InlineData(61, "z")]
    [InlineData(62, "10")]
    [InlineData(3844, "100")]
    [InlineData(10000, "2bI")]
    public void EncodesPositiveIds(int id, string expected)
    {
        Assert.Equal(expected, Base62.Encode(id));
    }
}
