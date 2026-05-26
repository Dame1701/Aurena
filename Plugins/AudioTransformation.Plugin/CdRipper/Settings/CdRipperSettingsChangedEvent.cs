// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;

namespace AudioTransformation.Plugin.CdRipper.Settings;

public record CdRipperSettingsChangedEvent(
    string Device,
    ParanoiaMode ParanoiaMode
) : AppEvent;
