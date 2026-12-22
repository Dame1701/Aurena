// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Aurena.Infrastructure.Services;

// The secret-side counterpart to ISettingsPersistenceService: instead of mapping a settings-changed
// event into JSON, it maps the event's secret field(s) into the OS credential store. A section that
// carries both plain settings and a secret registers with both services — the secret never reaches
// the JSON.
public interface ISecretPersistenceService
{
    // Registers, for TEvent, an extractor yielding the (key, value) secrets to store when the event is
    // published. A null-or-empty value clears that key, so blanking a field in the editor removes the
    // stored secret.
    void Register<TEvent>(Func<TEvent, IEnumerable<(string Key, string? Value)>> extract)
        where TEvent : AppEvent;
}