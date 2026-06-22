// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;

namespace Aurena.Audio.Pcm;

// The slice of GStreamerPcmBridge the routing engine and crossfade orchestrator drive.
// Extracted so their state machines can be tested without a live GStreamer pipeline.
internal interface IPcmBridge
{
    float Volume { get; set; }
    void SetPrimary(IPcmSampleProvider? provider);
    void SetFade(IPcmSampleProvider? provider);
    void ClearFade();
    void Play();
    void Pause();
    void Flush();
    void PrepareSeek();
    void NotifySeek();
    void SetFactors(float primary, float fade);
    void PromoteFade();
    void SetOutputDevice(string? deviceName);
}