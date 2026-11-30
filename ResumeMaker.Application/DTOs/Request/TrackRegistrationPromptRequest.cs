//added
using System;
using System.Collections.Generic;
using System.Text;
using System.ComponentModel.DataAnnotations;
using ResumeMaker.Domain.Enums;

namespace ResumeMaker.Application.DTOs.Request;

public sealed record TrackRegistrationPromptRequest(
    RegistrationPromptEventType EventType,
    [StringLength(200)] string SourcePage,
    [StringLength(150)] string? TemplateSlug = null,
    [StringLength(128)] string? AnonymousSessionId = null);
