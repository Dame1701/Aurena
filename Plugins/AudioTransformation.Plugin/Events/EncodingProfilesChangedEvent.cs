// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace AudioTransformation.Plugin.Events;

internal sealed record EncodingProfilesChangedEvent : AppEvent, IDomainEvent;