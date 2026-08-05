// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Services;

namespace Aurena.Core;

public interface IPcmProviderEngine : IMediaPlayerEngine
{
    IPcmSampleProvider? Provider { get; }
}