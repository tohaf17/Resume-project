using Npgsql;

namespace ResumeMaker.Infrastructure.Persistence;

public static class ConnectionStringNormalizer
{
    public static string Normalize(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");

        var value = connectionString.Trim();
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != "postgresql" && uri.Scheme != "postgres"))
        {
            return value;
        }

        var userInfoSeparator = uri.UserInfo.IndexOf(':');
        var username = userInfoSeparator >= 0
            ? uri.UserInfo[..userInfoSeparator]
            : uri.UserInfo;
        var password = userInfoSeparator >= 0
            ? uri.UserInfo[(userInfoSeparator + 1)..]
            : string.Empty;

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort ? 5432 : uri.Port,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
            Username = Uri.UnescapeDataString(username),
            Password = Uri.UnescapeDataString(password),
            SslMode = SslMode.Require
        };

        return builder.ConnectionString;
    }
}
