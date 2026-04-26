// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace Audora.Core.Extensions;

public static class LoggerExtensions
{
    public static void LogUiOperationFailed(this ILogger logger, string operation, Exception ex)
    {
        logger.LogError(ex, "Failed to {Operation} in UI", operation);
    }
}
