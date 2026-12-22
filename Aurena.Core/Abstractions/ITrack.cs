// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Abstractions;

public interface ITrack
{
    TrackId Id { get; }
    SourceId SourceId { get; }
    string Name { get; }
    int Index { get; }
    int DiscNumber { get; }
    TimeSpan Duration { get; }
    string FilePath { get; }
    int SubsongIndex { get; }
}