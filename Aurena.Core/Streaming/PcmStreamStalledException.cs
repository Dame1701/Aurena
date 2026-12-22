// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Streaming;

/// <summary>
///     A <see cref="PcmStream" /> produced no audio for its stall timeout while still claiming not to have
///     ended — the on-demand synthesiser behind it (a wedged retro tune) has stopped delivering. Thrown to
///     unwind a read that would otherwise spin forever.
///     <para>
///         This is an <b>expected, per-track</b> outcome — the offending track is simply recorded as failed
///         (a red row in the Scan tab) and processing carries on — not a program fault. A consumer that
///         observes it during teardown logs it as a concise warning rather than a stack-traced error.
///     </para>
/// </summary>
public sealed class PcmStreamStalledException(string message) : Exception(message);