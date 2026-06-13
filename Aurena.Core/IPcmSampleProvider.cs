// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core;

public interface IPcmSampleProvider
{
    (byte[] Data, bool HasEnded) FillBuffer();

    // The provider owns the playback clock: it reports the current position and the media's
    // total duration off the same ruler, so every engine reads both from one place instead of
    // reinventing position tracking. Always sets duration to the best-known total (may be Zero
    // until known); returns true once a real position against a non-zero duration is available.
    bool TryGetPosition(out TimeSpan position, out TimeSpan duration);

    void Seek(TimeSpan target);

    event EventHandler? EndReached;
}