// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Services;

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