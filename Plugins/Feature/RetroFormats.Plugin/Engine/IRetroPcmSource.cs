// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace RetroFormats.Plugin.Engine;

// The synthesis surface RetroPcmStream pulls from: the slice of RetroPcmProvider the stream needs to render a
// tune to PCM on demand. Extracted so the stream can be driven by a test double (a wedged/never-yielding
// synthesiser) without a real NostalgicPlayer agent — the live implementation is RetroPcmProvider.
internal interface IRetroPcmSource : IDisposable
{
    int SampleRate { get; }
    int ChannelCount { get; }
    void StartRendering();
    void StopRendering();
    (byte[] Data, bool HasEnded) FillBuffer();
}
