// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Audio.Pcm;

// The slice of GStreamerPcmBridge the routing engine and crossfade orchestrator drive.
// Extracted so their state machines can be tested without a live GStreamer pipeline.
internal interface IPcmBridge
{
    float Volume { get; set; }

    // Per-track loudness-normalisation multiplier (linear, 1.0 = 0 dB = no change), applied to the PCM
    // before it reaches the EQ element — the pre-EQ gain stage. Set by LoudnessGainCoordinator on each
    // track change; composes with, rather than fights, the user Volume and the Auto-EQ curve.
    float LoudnessGain { get; set; }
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