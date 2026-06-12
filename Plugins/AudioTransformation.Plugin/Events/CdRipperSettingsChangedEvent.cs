// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using AudioTransformation.Plugin.CdRipper.Settings;
using Audora.Core.Events;

namespace AudioTransformation.Plugin.Events;

internal record CdRipperSettingsChangedEvent(string Device, ParanoiaMode ParanoiaMode) : AppEvent;