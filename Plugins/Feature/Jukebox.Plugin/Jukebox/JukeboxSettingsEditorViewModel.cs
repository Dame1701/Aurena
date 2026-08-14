// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Reactive;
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

    public JukeboxSettingsEditorViewModel(IMemoryMessageBus messageBus, JukeboxSettings settings)
    {
        _messageBus = messageBus;
        _settings = settings;

        CooldownEnabled = settings.CooldownEnabled;
        CooldownDurationSeconds = settings.CooldownDurationSeconds;

        ApplyCommand = ReactiveCommand.Create(Apply,
            this.WhenAnyValue(
                x => x.CooldownEnabled,
                x => x.CooldownDurationSeconds,
                (enabled, duration) => !enabled || duration is >= 5 and <= 300));
    }

    public override IconDescriptor Icon => GeometryIcons.Jukebox;
    public override string FriendlyName => "Jukebox";
    public override string EditorName => "Jukebox";
    public override bool IsTabEditor => true;

    public bool CooldownEnabled
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int CooldownDurationSeconds
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> ApplyCommand { get; }

    private void Apply()
    {
        _settings.CooldownEnabled = CooldownEnabled;
        _settings.CooldownDurationSeconds = CooldownDurationSeconds;
        _messageBus.Publish(new JukeboxSettingsChangedEvent(CooldownEnabled, CooldownDurationSeconds));
    }
}