using ResumeMaker.Application.DTOs;
using ResumeMaker.Application.DTOs.Request;

namespace ResumeMaker.Application.Interfaces.Services;

public interface IAccountProfileService
{
    Task<UserDto?> GetProfileAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<(UserDto? Profile, string? Error)> UpdateProfileAsync(
        Guid userId,
        UpdateAccountProfileRequest? request,
        CancellationToken cancellationToken = default);
}
