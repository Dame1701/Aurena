// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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