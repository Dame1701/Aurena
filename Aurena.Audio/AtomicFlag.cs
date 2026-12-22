// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Audio;

// A one-shot cross-thread signal: a producer thread raises it; a single consumer thread reads-and-clears
// it atomically. Backed by an int (0/1) rather than a bool because there is no atomic API for bool —
// Interlocked.Exchange is what makes Consume lossless against a Set that races between the read and the
// clear of a plain read/modify/write. Use this only for edge signals that the consumer drains each pass
// (e.g. "the next buffer must be flagged discontinuous"), not for sustained state read without clearing.
//
// Mutable value type by design: declare it as a field and call methods on it in place. Do not expose it
// through a property getter or pass it by value — that operates on a copy and the signal is lost.
internal struct AtomicFlag
{
    private int _value;

    // Release-store a 1. Idempotent (setting twice before a Consume is the same as once), so it needs no
    // read-modify-write — only the consumer side does.
    public void Set() => Volatile.Write(ref _value, 1);

    // Atomically read the flag and clear it, returning whether it was raised since the last Consume.
    public bool Consume() => Interlocked.Exchange(ref _value, 0) != 0;
}