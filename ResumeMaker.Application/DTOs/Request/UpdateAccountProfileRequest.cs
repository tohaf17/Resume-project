namespace ResumeMaker.Application.DTOs.Request;

public sealed record UpdateAccountProfileRequest(
    string? FirstName,
    string? LastName,
    string? PhoneNumber);
