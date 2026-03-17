// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Material.Icons;
using ReactiveUI;

namespace Audora.UI.Editors;

public class SettingsEditorViewModel : EditorViewModel
{
    private readonly IMemoryMessageBus _messageBus;

    private bool _crossfadeEnabled;
    private int  _crossfadeDurationSeconds;

    public SettingsEditorViewModel(IMemoryMessageBus messageBus, CrossfadeSettings crossfadeSettings)
    {
        _messageBus               = messageBus;
        _crossfadeEnabled         = crossfadeSettings.Enabled;
        _crossfadeDurationSeconds = crossfadeSettings.DurationSeconds;

        DecrementDurationCommand = ReactiveCommand.Create(() => CrossfadeDurationSeconds--);
        IncrementDurationCommand = ReactiveCommand.Create(() => CrossfadeDurationSeconds++);
    }

    public override MaterialIconKind Icon        => MaterialIconKind.Cog;
    public override string           FriendlyName => "Settings";
    public override string           EditorName   => "Settings";

    public ICommand DecrementDurationCommand { get; }
    public ICommand IncrementDurationCommand { get; }

    public bool CrossfadeEnabled
    {
        get => _crossfadeEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _crossfadeEnabled, value);
            PublishCrossfadeSettings();
        }
    }

    public int CrossfadeDurationSeconds
    {
        get => _crossfadeDurationSeconds;
        set
        {
            var clamped = Math.Clamp(value, 1, 30);
            this.RaiseAndSetIfChanged(ref _crossfadeDurationSeconds, clamped);
            PublishCrossfadeSettings();
        }
    }

    private void PublishCrossfadeSettings()
    {
        _messageBus.Publish(new CrossfadeSettingsChangedEvent(_crossfadeEnabled, _crossfadeDurationSeconds));
    }
}
