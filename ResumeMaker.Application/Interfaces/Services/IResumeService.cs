using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Response;

namespace ResumeMaker.Application.Interfaces.Services;

public interface IResumeService
{
    Task<CreateResumeResponse> CreateAsync(
        Guid userId,
        CreateResumeRequest request,
        CancellationToken cancellationToken = default);
}