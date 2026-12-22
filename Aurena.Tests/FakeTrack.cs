// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;

namespace Aurena.Tests;

// Something to put on the bus when a test needs a track to be playing and does not care which one. Shared
// rather than nested per fixture: the audio tests all reach for the same three-minute nothing, and a second
// copy is a second thing to keep in step with ITrack.
internal sealed class FakeTrack : ITrack
{
    public TrackId Id { get; } = TrackId.Generate();
    public SourceId SourceId { get; } = SharedTestData.Source;
    public string Name => "track";
    public int Index => 0;
    public int DiscNumber => 0;
    public TimeSpan Duration => TimeSpan.FromMinutes(3);
    public string FilePath => string.Empty;
    public int SubsongIndex => 0;
}
