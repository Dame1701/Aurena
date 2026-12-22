// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Remote;

namespace Aurena.Themes;

/// <summary>
///     Host-side <see cref="IAccentColourResolver" /> that mirrors the desktop accent for the
///     Remote web UI. Tracks the live theme choice via <see cref="ThemeSettingsChangedEvent" />
///     and republishes a resolved <see cref="AccentColourChangedEvent" /> so the SSE relay can
///     push the new colour to connected clients without needing any platform-accent logic.
/// </summary>
public sealed class AppAccentColourResolver : IAccentColourResolver
{
    private const string FallbackAccent = "#7853d5";

    private readonly IMemoryMessageBus _messageBus;
    private string _accentSource;
    private string? _customAccentHex;

    public AppAccentColourResolver(ThemeSettings settings, IMemoryMessageBus messageBus)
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

        var system = AccentColourService.TryReadKdeAccentColour();
        return system is { } c ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : FallbackAccent;
    }

    private void OnThemeSettingsChanged(ThemeSettingsChangedEvent e)
    {
        _accentSource = e.AccentSource;
        _customAccentHex = e.CustomAccentColour;
        _messageBus.Publish(new AccentColourChangedEvent(GetAccentHex()));
    }
}