// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Services;

namespace Aurena.Core;

public interface IPcmProviderEngine : IMediaPlayerEngine
{
    IPcmSampleProvider? Provider { get; }
}