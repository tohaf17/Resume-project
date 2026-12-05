using System;
using System.Collections.Generic;
using System.Text;

namespace ResumeMaker.Application.DTOs.Responses
{
    public record AccountDeletionStatusResponse(
        Guid RequestId,
        string Status,
        DateTime RequestedAt,
        DateTime? CompletedAt = null,
        string? StatusAccessToken = null);
}
