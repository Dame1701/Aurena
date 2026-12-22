// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Infrastructure.Data.Reconciliation;

// One pending reconciliation. Kind selects the handler; TargetId is the entity to re-derive (e.g. an
// album id). Unique on (Kind, TargetId) so re-queuing the same target updates rather than duplicates.
// Attempts + LastError support backoff and a poison cap, and leave a diagnostic trail for a parked entry.
internal sealed class PendingReconciliation
{
    public Guid Id { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string TargetId { get; set; } = string.Empty;
    public int Attempts { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime? LastAttemptUtc { get; set; }
    public string? LastError { get; set; }
}