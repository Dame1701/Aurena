// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using MessagePack;

namespace AudioTransformation.Plugin.Encoding;

[MessagePackObject(true)]
public sealed record EncodingProfilesChangedEvent : AppEvent;