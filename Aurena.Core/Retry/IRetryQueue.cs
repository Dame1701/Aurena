// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Retry;

// A durable, cross-cutting queue of operations to retry. An operation that fails in a way that a later
// attempt could fix (e.g. a bulk index push that lost one batch) records itself here by a string Kind
// and a TargetId; a background processor drains the queue, dispatching each entry to the IRetryHandler
// registered for its Kind, and removes it once the retry succeeds. Persisted so retries survive a
// restart. Generic by design — new retryable operations add a Kind and a handler, not a new table.
public interface IRetryQueue
{
    Task EnqueueAsync(string kind, string targetId, string? error = null,
        CancellationToken cancellationToken = default);
}