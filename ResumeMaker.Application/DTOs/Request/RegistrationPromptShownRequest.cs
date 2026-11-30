namespace ResumeMaker.Application.DTOs.Request;

public sealed record RegistrationPromptShownRequest(string EventType, string Trigger, Guid? GuestSessionId = null);
