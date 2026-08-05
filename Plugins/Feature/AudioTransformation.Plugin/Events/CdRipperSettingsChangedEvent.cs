// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.CdRipper;
using Aurena.Core.Events;

namespace AudioTransformation.Plugin.Events;

internal record CdRipperSettingsChangedEvent(string Device, ParanoiaMode ParanoiaMode) : AppEvent, IDomainEvent;