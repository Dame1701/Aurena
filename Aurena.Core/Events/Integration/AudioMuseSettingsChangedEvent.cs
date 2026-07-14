// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

public sealed record AudioMuseSettingsChangedEvent(
    bool Enabled,
    string Url,
    string ApiToken,
    string AiProvider,
    string AiModel,
    string OllamaServerUrl) : AppEvent, IIntegrationEvent;