using Npgsql;
using QuickRoute.Services;
using Xunit;

namespace QuickRoute.Tests;

public class NeonConnectionTests
{
    [Fact]
    public void ConvertsEscapedCredentialsAndEnforcesTls()
    {
        var connection = NeonConnection.FromUri(
            "postgresql://sample:sample%3B%40%3A@ep-example.aws.neon.tech/neondb?sslmode=require");
        var settings = new NpgsqlConnectionStringBuilder(connection);
        Assert.Equal("sample;@:", settings.Password);
        Assert.Equal("ep-example.aws.neon.tech", settings.Host);
        Assert.Equal("neondb", settings.Database);
        Assert.Equal(5432, settings.Port);
        Assert.Equal(SslMode.VerifyFull, settings.SslMode);
        Assert.Equal(ChannelBinding.Require, settings.ChannelBinding);
    }

    [Theory]
    [InlineData("postgresql://sample:example@notneon.tech/neondb")]
    [InlineData("postgresql://sample@ep-example.aws.neon.tech/neondb")]
    public void RejectsInvalidConfigurationWithoutEchoingCredentials(string uri)
    {
        var error = Assert.Throws<InvalidOperationException>(() => NeonConnection.FromUri(uri));
        Assert.DoesNotContain("sample", error.Message);
    }
}
