// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Services;

namespace Audora.Core;

public interface IPcmProviderEngine : IMediaPlayerEngine
{
    IPcmSampleProvider? Provider { get; }
}