// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Services;

public interface IEngineContributor
{
    IReadOnlySet<string> Extensions { get; }
    IMediaPlayerEngine CreateEngine();
}