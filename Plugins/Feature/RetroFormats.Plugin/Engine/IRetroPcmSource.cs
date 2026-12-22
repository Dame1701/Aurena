// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace RetroFormats.Plugin.Engine;

// The synthesis surface RetroPcmStream pulls from: the slice of RetroPcmProvider the stream needs to render a
// tune to PCM on demand. Extracted so the stream can be driven by a test double (a wedged/never-yielding
// synthesiser) without a real NostalgicPlayer agent — the live implementation is RetroPcmProvider.
internal interface IRetroPcmSource : IDisposable
{
    int SampleRate { get; }
    int ChannelCount { get; }

    // The encoding FillBuffer hands out — the ruler its byte counts are measured against. Offline rendering
    // asks for 16-bit (what the WAV header it writes declares); playback asks for the bus's float.
    PcmFormat Format { get; }
    void StartRendering();
    void StopRendering();
    (byte[] Data, bool HasEnded) FillBuffer();
}