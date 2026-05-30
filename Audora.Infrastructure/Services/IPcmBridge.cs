// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Infrastructure.Services;

// The slice of GStreamerPcmBridge the crossfade orchestrator drives: ramp the primary/fade
// mix factors, and promote the faded-in pipeline to primary. Extracted so the orchestrator's
// timing/state machine can be tested without a live GStreamer pipeline.
internal interface IPcmBridge
{
    void SetFactors(float primary, float fade);
    void PromoteFade();
}
