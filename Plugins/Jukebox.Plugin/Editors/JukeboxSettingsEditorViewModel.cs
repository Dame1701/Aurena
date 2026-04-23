// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.UI.Editors;
using Avalonia.Media;
using Jukebox.Plugin.Assets;
using Jukebox.Plugin.Configuration;
using Material.Icons;
using ReactiveUI;

namespace Jukebox.Plugin.Editors;

public class JukeboxSettingsEditorViewModel : EditorViewModel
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

        DecrementDurationCommand = ReactiveCommand.Create(
            () =>
            {
                if (CooldownDurationSeconds > 5)
                {
                    CooldownDurationSeconds--;
                }
            },
            this.WhenAnyValue(x => x.CooldownDurationSeconds, d => d > 5));

        IncrementDurationCommand = ReactiveCommand.Create(
            () =>
            {
                if (CooldownDurationSeconds < 300)
                {
                    CooldownDurationSeconds++;
                }
            },
            this.WhenAnyValue(x => x.CooldownDurationSeconds, d => d < 300));
    }

    public override MaterialIconKind Icon => MaterialIconKind.QueueMusic;
    public override Geometry? CustomIconGeometry => JukeboxIconGeometry.Instance;
    public override string FriendlyName => "Jukebox";
    public override string EditorName => "Jukebox";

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
    public ReactiveCommand<Unit, Unit> DecrementDurationCommand { get; }
    public ReactiveCommand<Unit, Unit> IncrementDurationCommand { get; }

    private void Apply()
    {
        _settings.CooldownEnabled = CooldownEnabled;
        _settings.CooldownDurationSeconds = CooldownDurationSeconds;
        _settings.Save();
        _messageBus.Publish(new JukeboxSettingsChangedEvent(CooldownEnabled, CooldownDurationSeconds));
    }
}