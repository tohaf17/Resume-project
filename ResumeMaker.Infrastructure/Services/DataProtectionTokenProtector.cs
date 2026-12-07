using Microsoft.AspNetCore.DataProtection;
using ResumeMaker.Application.Interfaces.Services;

namespace ResumeMaker.Infrastructure.Services;

public sealed class DataProtectionTokenProtector(IDataProtectionProvider dataProtectionProvider) : ITokenProtector
{
    private readonly IDataProtector _protector =
        dataProtectionProvider.CreateProtector("ResumeMaker.OAuthIntegrations.Tokens.v1");

    public string Protect(string plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        return _protector.Protect(plaintext);
    }

    public string Unprotect(string protectedData)
    {
        ArgumentNullException.ThrowIfNull(protectedData);
        return _protector.Unprotect(protectedData);
    }
}
