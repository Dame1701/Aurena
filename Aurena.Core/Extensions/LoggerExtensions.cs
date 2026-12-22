// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.Logging;

namespace Aurena.Core.Extensions;

public static class LoggerExtensions
{
    public static void LogUiOperationFailed(this ILogger logger, string operation, Exception ex)
    {
        logger.LogError(ex, "Failed to {Operation} in UI", operation);
    }
}