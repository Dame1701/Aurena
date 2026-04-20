// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Services;

public interface IEmailService
{
    bool IsConfigured { get; }

    Task<bool> SendAsync(
        string to,
        string subject,
        string body,
        string? attachmentPath = null,
        CancellationToken ct = default);
}
