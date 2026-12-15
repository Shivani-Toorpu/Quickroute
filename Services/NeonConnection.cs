using Npgsql;

namespace QuickRoute.Services;

public static class NeonConnection
{
    // Accept the direct PostgreSQL URI from Neon's Connect dialog. Never log it.
    public static string FromUri(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("postgresql" or "postgres") ||
            !uri.Host.EndsWith(".neon.tech", StringComparison.OrdinalIgnoreCase) ||
            uri.AbsolutePath.Length < 2 || uri.Fragment.Length != 0)
            throw new InvalidOperationException("Expected a Neon PostgreSQL connection URI.");

        var credentials = uri.UserInfo.Split(':', 2);
        if (credentials.Length != 2 || credentials.Any(string.IsNullOrEmpty))
            throw new InvalidOperationException("The Neon URI requires a username and password.");

        return new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort ? 5432 : uri.Port,
            Database = Uri.UnescapeDataString(uri.AbsolutePath[1..]),
            Username = Uri.UnescapeDataString(credentials[0]),
            Password = Uri.UnescapeDataString(credentials[1]),
            SslMode = SslMode.VerifyFull,
            ChannelBinding = ChannelBinding.Require,
            MaxPoolSize = 10,
            MaxAutoPrepare = 10,
            AutoPrepareMinUsages = 3
        }.ConnectionString;
    }
}
