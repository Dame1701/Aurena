// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Services;

public interface IEngineContributor
{
    IReadOnlySet<string> Extensions { get; }
    IMediaPlayerEngine CreateEngine();
}