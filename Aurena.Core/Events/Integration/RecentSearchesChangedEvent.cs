// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;

namespace Aurena.Core.Events;

// The rolling list of recent global-search terms, most-recent-first, published whenever it changes so the
// host can persist it (Shell:RecentSearches) and restore it on the next launch. Integration: the concrete
// subscriber (SettingsPersistenceService) lives in another assembly. Deeply immutable per the events rule.
public sealed record RecentSearchesChangedEvent(ImmutableArray<string> Terms) : AppEvent, IIntegrationEvent;