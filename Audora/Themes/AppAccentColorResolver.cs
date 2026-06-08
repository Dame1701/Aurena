// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Remote;

namespace Audora.Themes;

/// <summary>
///     Host-side <see cref="IAccentColorResolver" /> that mirrors the desktop accent for the
///     Remote web UI. Tracks the live theme choice via <see cref="ThemeSettingsChangedEvent" />
///     and republishes a resolved <see cref="RemoteAccentChangedEvent" /> so the SSE relay can
///     push the new colour to connected clients without needing any platform-accent logic.
/// </summary>
public sealed class AppAccentColorResolver : IAccentColorResolver
{
    private const string FallbackAccent = "#7853d5";

    private readonly IMemoryMessageBus _messageBus;
    private string _accentSource;
    private string? _customAccentHex;

    public AppAccentColorResolver(ThemeSettings settings, IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;
        _accentSource = settings.AccentSource;
        _customAccentHex = settings.CustomAccentColour;

        messageBus.Subscribe<ThemeSettingsChangedEvent>(OnThemeSettingsChanged);
    }

    public string GetAccentHex()
    {
        if (string.Equals(_accentSource, "Custom", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(_customAccentHex))
        {
            return _customAccentHex;
        }

        var system = AccentColourService.TryReadKdeAccentColor();
        return system is { } c ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : FallbackAccent;
    }

    private void OnThemeSettingsChanged(ThemeSettingsChangedEvent e)
    {
        _accentSource = e.AccentSource;
        _customAccentHex = e.CustomAccentColour;
        _messageBus.Publish(new RemoteAccentChangedEvent(GetAccentHex()));
    }
}
