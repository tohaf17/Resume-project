namespace ResumeMaker.Application.DTOs.Request;

public sealed record ClaimDraftRequest(Guid DraftId, Guid? GuestSessionId = null);
