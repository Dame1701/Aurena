// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

// Reports search-index build progress during startup so the splash can show "Indexing albums X of Y".
// Published per chunk while the index is (re)built; only fires when there is actually work to do.
public sealed record LibraryIndexingProgressEvent(int Current, int Total) : AppEvent, IIntegrationEvent;