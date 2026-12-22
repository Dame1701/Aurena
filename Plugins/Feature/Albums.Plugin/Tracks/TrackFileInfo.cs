// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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
    int BitDepth);
