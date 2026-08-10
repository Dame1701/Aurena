// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Tracks;

internal sealed record TrackFileInfo(
    string Container,
    string Codec,
    int BitrateKbps,
    bool BitrateIsApproximate,
    int Channels,
    int SampleRateHz,
    int BitDepth,
    TimeSpan Duration);