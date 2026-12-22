// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core;

public interface IPcmSampleProvider
{
    // The shape of the bytes FillBuffer hands out. The bridge sizes its mix blocks and stamps its
    // timeline from this rather than from assumed constants, and compares it against the bus format to
    // decide whether the pipeline needs reconfiguring before this provider's audio can flow.
    //
    // A decoder does not know its stream's real rate until it has prerolled, so this may report an
    // invalid format (IsValid == false) for the first few milliseconds of a track's life. Callers must
    // treat that as "not yet known" and wait, never as a format to configure against.
    PcmFormat Format { get; }

    (byte[] Data, bool HasEnded) FillBuffer();

    // The provider owns the playback clock: it reports the current position and the media's
    // total duration off the same ruler, so every engine reads both from one place instead of
    // reinventing position tracking. Always sets duration to the best-known total (may be Zero
    // until known); returns true once a real position against a non-zero duration is available.
    bool TryGetPosition(out TimeSpan position, out TimeSpan duration);

    void Seek(TimeSpan target);

    event EventHandler? EndReached;
}