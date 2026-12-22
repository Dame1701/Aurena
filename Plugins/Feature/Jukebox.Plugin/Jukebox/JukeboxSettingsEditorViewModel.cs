// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MessageBus;
using Aurena.UI.Editors;
using Aurena.UI.Icons;
using Jukebox.Plugin.Events;
using ReactiveUI;

namespace Jukebox.Plugin.Jukebox;

internal class JukeboxSettingsEditorViewModel : EditorViewModel
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly JukeboxSettings _settings;
    private int _cooldownDurationSeconds;
    private bool _cooldownEnabled;

    public JukeboxSettingsEditorViewModel(IMemoryMessageBus messageBus, JukeboxSettings settings)
    {
        _messageBus = messageBus;
        _settings = settings;

        // Reflect the persisted values into the backing fields directly so restore doesn't publish.
        _cooldownEnabled = settings.CooldownEnabled;
        _cooldownDurationSeconds = settings.CooldownDurationSeconds;
    }

    public override IconDescriptor Icon => GeometryIcons.Jukebox;
    public override string FriendlyName => "Jukebox";
    public override string EditorName => "Jukebox";
    public override bool IsTabEditor => true;

    public bool CooldownEnabled
    {
        get => _cooldownEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _cooldownEnabled, value);
            Apply();
        }
    }

    public int CooldownDurationSeconds
    {
        get => _cooldownDurationSeconds;
        set
        {
            this.RaiseAndSetIfChanged(ref _cooldownDurationSeconds, value);
            Apply();
        }
    }

    // The stepper clamps the duration to 5–300, so every edit is valid to apply as it lands.
    private void Apply()
    {
        _settings.CooldownEnabled = _cooldownEnabled;
        _settings.CooldownDurationSeconds = _cooldownDurationSeconds;
        _messageBus.Publish(new JukeboxSettingsChangedEvent(_cooldownEnabled, _cooldownDurationSeconds));
    }
}