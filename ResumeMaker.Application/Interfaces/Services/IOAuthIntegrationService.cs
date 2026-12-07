using ResumeMaker.Application.DTOs.Integrations;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;

namespace ResumeMaker.Application.Interfaces.Services;

public interface IOAuthIntegrationService
{
    bool TryParseProvider(string? slug, out IntegrationProvider provider);
    string ToSlug(IntegrationProvider provider);

    Task<IReadOnlyList<AdminIntegrationStatusDto>> GetAdminIntegrationsAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserIntegrationStatusDto>> GetUserIntegrationsAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<StartOAuthConnectResult> StartConnectAsync(
        Guid actorId,
        string actorRole,
        IntegrationProvider provider,
        string? redirectPath,
        CancellationToken cancellationToken = default);

    Task<OAuthCallbackResult> HandleCallbackAsync(
        IntegrationProvider provider,
        string expectedActorRole,
        string? code,
        string? state,
        string? error,
        string? sessionBindingToken,
        CancellationToken cancellationToken = default);

    Task DisconnectAdminAsync(
        Guid adminId,
        IntegrationProvider provider,
        CancellationToken cancellationToken = default);

    Task DisconnectUserAsync(
        Guid userId,
        IntegrationProvider provider,
        CancellationToken cancellationToken = default);

    Task<(IntegrationToken Token, string AccessToken)> GetValidUserAccessTokenAsync(
        Guid userId,
        IntegrationProvider provider,
        CancellationToken cancellationToken = default);
}
