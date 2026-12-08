using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ResumeMaker.Application.DTOs;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Infrastructure.Persistence;

namespace ResumeMaker.Infrastructure.Services;

public sealed partial class AccountProfileService(AppDbContext dbContext) : IAccountProfileService
{
    [GeneratedRegex(@"^\+?[0-9\s\-()]{7,25}$", RegexOptions.CultureInvariant)]
    private static partial Regex PhoneRegex();

    public async Task<UserDto?> GetProfileAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        return user is null ? null : MapToDto(user);
    }

    public async Task<(UserDto? Profile, string? Error)> UpdateProfileAsync(
        Guid userId,
        UpdateAccountProfileRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return (null, "Тіло запиту не може бути порожнім.");

        var firstName = NormalizeOptional(request.FirstName);
        var lastName = NormalizeOptional(request.LastName);
        var phoneNumber = NormalizeOptional(request.PhoneNumber);

        if (firstName is { Length: > 100 })
            return (null, "Ім'я не може перевищувати 100 символів.");
        if (lastName is { Length: > 100 })
            return (null, "Прізвище не може перевищувати 100 символів.");
        if (phoneNumber is not null && (phoneNumber.Length > 32 || !PhoneRegex().IsMatch(phoneNumber)))
            return (null, "Некоректний формат номера телефону.");

        var user = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
            return (null, "Користувача не знайдено.");

        user.FirstName = firstName;
        user.LastName = lastName;
        user.PhoneNumber = phoneNumber;

        await dbContext.SaveChangesAsync(cancellationToken);
        return (MapToDto(user), null);
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static UserDto MapToDto(Domain.Entities.User user) =>
        new(
            user.Id,
            user.TelegramUsername,
            user.Role.ToString(),
            user.FirstName,
            user.LastName,
            user.PhoneNumber,
            user.Email);
}
