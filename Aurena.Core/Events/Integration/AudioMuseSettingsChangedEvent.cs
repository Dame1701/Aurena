// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

public sealed record AudioMuseSettingsChangedEvent(
    bool Enabled,
    string Url,
    string ApiToken,
    string AiProvider,
    string AiModel,
    string OllamaServerUrl) : AppEvent, IIntegrationEvent;