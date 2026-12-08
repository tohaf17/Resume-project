namespace ResumeMaker.Application.DTOs;

public record UserDto(
    Guid Id,
    string? TelegramUsername,
    string Role,
    string? FirstName = null,
    string? LastName = null,
    string? PhoneNumber = null,
    string? Email = null);
