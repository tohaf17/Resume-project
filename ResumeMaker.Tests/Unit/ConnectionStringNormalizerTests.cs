using ResumeMaker.Infrastructure.Persistence;
using Npgsql;
using Xunit;

namespace ResumeMaker.Tests.Unit;

public sealed class ConnectionStringNormalizerTests
{
    [Fact]
    public void Normalize_ConvertsNeonPostgresUriToNpgsqlConnectionString()
    {
        var result = ConnectionStringNormalizer.Normalize(
            "postgresql://neon_user:p%40ssword@ep-example.eu-west-1.aws.neon.tech/neondb?sslmode=require");

        Assert.Contains("Host=ep-example.eu-west-1.aws.neon.tech", result);
        Assert.Contains("Port=5432", result);
        Assert.Contains("Database=neondb", result);
        Assert.Contains("Username=neon_user", result);
        Assert.Contains("Password=p@ssword", result);
        Assert.Contains("SSL Mode=Require", result);
    }

    [Fact]
    public void Normalize_PreservesAdoNetConnectionString()
    {
        const string connectionString =
            "Host=localhost;Port=5432;Database=ResumeMakerDb;Username=postgres;Password=postgres";

        Assert.Equal(connectionString, ConnectionStringNormalizer.Normalize(connectionString));
    }

    [Fact]
    public void Normalize_EscapesSpecialCharactersInMalformedAdoNetPassword()
    {
        var result = ConnectionStringNormalizer.Normalize(
            "Host=localhost; Database=resumedb; Username=owner; Password=pass;word; SSL Mode=VerifyFull; Channel Binding=Require;");

        var parsed = new NpgsqlConnectionStringBuilder(result);

        Assert.Equal("pass;word", parsed.Password);
        Assert.Equal("VerifyFull", parsed.SslMode.ToString());
    }

    [Fact]
    public void Normalize_RemovesOuterQuotesFromConnectionString()
    {
        var result = ConnectionStringNormalizer.Normalize(
            "\"Host=localhost;Database=resumedb;Username=owner;Password=secret;SSL Mode=Require;\"");

        Assert.Contains("Host=localhost", result);
        Assert.Contains("Password=secret", result);
    }
}
