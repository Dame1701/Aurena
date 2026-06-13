// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Nodes;
using Aurena.Core.Events;

namespace Aurena.Infrastructure.Services;

public interface ISettingsPersistenceService
{
    void Register<TEvent>(string section, Action<TEvent, JsonObject> mutate) where TEvent : AppEvent;
}