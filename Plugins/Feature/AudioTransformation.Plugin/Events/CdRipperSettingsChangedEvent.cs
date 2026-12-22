// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.CdRipper;
using Aurena.Core.Events;

namespace AudioTransformation.Plugin.Events;

internal record CdRipperSettingsChangedEvent(string Device, ParanoiaMode ParanoiaMode) : AppEvent, IDomainEvent;