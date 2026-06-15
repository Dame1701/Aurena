// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Infrastructure.Retry;

// One queued retry. Kind selects the handler; TargetId is the entity to re-process (e.g. an album id).
// Unique on (Kind, TargetId) so re-queuing the same target updates rather than duplicates. Attempts +
// LastError support backoff and a poison cap, and leave a diagnostic trail for a maxed-out entry.
internal sealed class PendingRetry
{
    public Guid Id { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string TargetId { get; set; } = string.Empty;
    public int Attempts { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime? LastAttemptUtc { get; set; }
    public string? LastError { get; set; }
}
