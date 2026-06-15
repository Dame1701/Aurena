// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Retry;

// Performs the retry for one Kind of queued operation. Implementations register in DI; the retry
// processor matches a pending entry's Kind to its handler. A retry must be idempotent — it can run more
// than once (the same entry may be retried after a crash, or queued more than once) and must converge to
// the correct state. Throwing signals the attempt failed and should be retried later; returning normally
// signals success and the entry is removed.
public interface IRetryHandler
{
    string Kind { get; }

    Task RetryAsync(string targetId, CancellationToken cancellationToken = default);
}
