using QuickRoute.Services;
using Xunit;

namespace QuickRoute.Tests;

public class Base62Tests
{
    [Theory]
    [InlineData(61, "z")]
    [InlineData(62, "10")]
    public void EncodesPositiveIds(int id, string expected)
    {
        Assert.Equal(expected, Base62.Encode(id));
    }
}
