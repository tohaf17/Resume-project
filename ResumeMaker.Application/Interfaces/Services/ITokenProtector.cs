namespace ResumeMaker.Application.Interfaces.Services;

public interface ITokenProtector
{
    string Protect(string plaintext);
    string Unprotect(string protectedData);
}
