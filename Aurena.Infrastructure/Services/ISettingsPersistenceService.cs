// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Nodes;
using Aurena.Core.Events;

namespace Aurena.Infrastructure.Services;

public interface ISettingsPersistenceService
{
    void Register<TEvent>(string section, Action<TEvent, JsonObject> mutate) where TEvent : AppEvent;
}