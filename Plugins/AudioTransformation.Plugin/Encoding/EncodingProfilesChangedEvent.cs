// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace AudioTransformation.Plugin.Encoding;

internal sealed record EncodingProfilesChangedEvent : AppEvent, IDomainEvent;