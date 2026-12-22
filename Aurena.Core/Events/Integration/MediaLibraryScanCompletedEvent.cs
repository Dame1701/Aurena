// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     Published by a media-library walker when its scan finishes (on every exit path — success,
///     error, or cancellation). <see cref="ItemsChanged" /> is the count of items added or updated,
///     used to gate post-scan work (e.g. the album artwork sweep). <see cref="Errors" /> lists any
///     problems hit during the scan so the central scan hub can surface them.
/// </summary>
public sealed record MediaLibraryScanCompletedEvent(
    MediaLibraryId Id,
    int ItemsChanged,
    ImmutableArray<string> Errors) : AppEvent, IIntegrationEvent;