// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Abstractions;

// A track whose FilePath is relative to a media pool's root. URL-backed and
// placeholder tracks remain plain ITrack — only pool-backed tracks carry a pool id.
public interface IFileTrack : ITrack
{
    MediaPoolId MediaPoolId { get; }
}