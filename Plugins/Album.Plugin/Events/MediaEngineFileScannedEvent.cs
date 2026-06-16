// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace Album.Plugin.Events;

// FilePath carries the file currently being scanned; a null FilePath is the scan-completion signal.
// Errors is populated only on that completion signal, listing any problems hit during the scan (e.g. an
// inaccessible media pool) so the UI can surface them rather than leaving the scan apparently frozen.
internal sealed record MediaEngineFileScannedEvent(string? FilePath, IReadOnlyList<string>? Errors = null)
    : AppEvent, IDomainEvent;