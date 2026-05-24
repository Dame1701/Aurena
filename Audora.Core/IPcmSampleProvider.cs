// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core;

public interface IPcmSampleProvider
{
    (byte[] Data, bool HasEnded) FillBuffer();
    event EventHandler? EndReached;
}