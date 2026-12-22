// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace AudioTransformation.Plugin.Events;

internal sealed record EncodingProfilesChangedEvent : AppEvent, IDomainEvent;