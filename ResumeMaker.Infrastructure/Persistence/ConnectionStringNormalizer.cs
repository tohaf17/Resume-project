using Npgsql;
using System.Text.RegularExpressions;

namespace ResumeMaker.Infrastructure.Persistence;

public static class ConnectionStringNormalizer
{
    public static string Normalize(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");

        var value = connectionString.Trim().Trim('"').Trim('\'').Trim();
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != "postgresql" && uri.Scheme != "postgres"))
        {
            return value.StartsWith("Host=", StringComparison.OrdinalIgnoreCase)
                ? NormalizeKeyValueConnectionString(value)
                : value;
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

    private static string NormalizeKeyValueConnectionString(string value)
    {
        try
        {
            return new NpgsqlConnectionStringBuilder(value).ConnectionString;
        }
        catch (ArgumentException)
        {
            var match = Regex.Match(
                value,
                @"Host\s*=\s*(?<host>.*?);\s*Database\s*=\s*(?<database>.*?);\s*Username\s*=\s*(?<username>.*?);\s*Password\s*=(?<password>.*?);\s*SSL Mode\s*=\s*(?<sslMode>.*?);(?:\s*Channel Binding\s*=\s*(?<channelBinding>.*?);?)?\s*$",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);

            if (!match.Success)
                throw;

            var sslMode = match.Groups["sslMode"].Value.Trim();
            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = match.Groups["host"].Value.Trim(),
                Database = match.Groups["database"].Value.Trim(),
                Username = match.Groups["username"].Value.Trim(),
                Password = match.Groups["password"].Value.Trim(),
                SslMode = Enum.TryParse<SslMode>(sslMode, true, out var parsedSslMode)
                    ? parsedSslMode
                    : SslMode.Require
            };

            return builder.ConnectionString;
        }
    }
}
