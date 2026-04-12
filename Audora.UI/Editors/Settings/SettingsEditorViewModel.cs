// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Material.Icons;
using ReactiveUI;

namespace Audora.UI.Editors;

public class SettingsEditorViewModel : EditorViewModel
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly VuMeterSettings _vuMeterSettings;
    private bool _pinkNoiseCorrection;

    // Subsonic fields
    private bool _subsonicEnabled;
    private int _subsonicPort;
    private string _subsonicUsername;
    private string _subsonicPassword;
    private string _subsonicStatus = string.Empty;

    // AudioMuse fields
    private string _audioMuseUrl;
    private string _audioMuseApiToken;
    private string _audioMuseAiProvider;
    private string _audioMuseAiModel;
    private string _audioMuseOllamaServerUrl;
    private bool _isApiTokenVisible;

    // Designer constructor
    public SettingsEditorViewModel() : this(new NullMessageBus(), new VuMeterSettings(), new SubsonicSettings(), new AudioMuseSettings())
    {
    }

    public SettingsEditorViewModel(
        IMemoryMessageBus messageBus,
        VuMeterSettings vuMeterSettings,
        SubsonicSettings subsonicSettings,
        AudioMuseSettings audioMuseSettings)
    {
        _messageBus = messageBus;
        _vuMeterSettings = vuMeterSettings;
        _pinkNoiseCorrection = vuMeterSettings.PinkNoiseCorrection;

        _subsonicEnabled = subsonicSettings.Enabled;
        _subsonicPort = subsonicSettings.Port;
        _subsonicUsername = subsonicSettings.Username;
        _subsonicPassword = subsonicSettings.Password;

        _audioMuseUrl = audioMuseSettings.Url;
        _audioMuseApiToken = audioMuseSettings.ApiToken;
        _audioMuseAiProvider = audioMuseSettings.AiProvider;
        _audioMuseAiModel = audioMuseSettings.AiModel;
        _audioMuseOllamaServerUrl = audioMuseSettings.OllamaServerUrl;

        ApplySubsonicCommand = ReactiveCommand.Create(ApplySubsonic);
        SaveAudioMuseCommand = ReactiveCommand.Create(SaveAudioMuse);
        ToggleApiTokenVisibilityCommand = ReactiveCommand.Create(ToggleApiTokenVisibility);

        messageBus.Subscribe<SubsonicServerStateChangedEvent>(OnServerStateChanged);
    }

    public override MaterialIconKind Icon => MaterialIconKind.Cog;
    public override string FriendlyName => "Settings";
    public override string EditorName => "Settings";
    public override double MinWidth => 660;

    // ── VU Meter ──────────────────────────────────────────────────────────────

    public bool PinkNoiseCorrection
    {
        get => _pinkNoiseCorrection;
        set
        {
            this.RaiseAndSetIfChanged(ref _pinkNoiseCorrection, value);
            _messageBus.Publish(new VuMeterSettingsChangedEvent(value, _vuMeterSettings.ShowEqVuMeter));
        }
    }

    // ── Subsonic Server ───────────────────────────────────────────────────────

    public bool SubsonicEnabled
    {
        get => _subsonicEnabled;
        set => this.RaiseAndSetIfChanged(ref _subsonicEnabled, value);
    }

    public int SubsonicPort
    {
        get => _subsonicPort;
        set => this.RaiseAndSetIfChanged(ref _subsonicPort, value);
    }

    public string SubsonicUsername
    {
        get => _subsonicUsername;
        set => this.RaiseAndSetIfChanged(ref _subsonicUsername, value);
    }

    public string SubsonicPassword
    {
        get => _subsonicPassword;
        set => this.RaiseAndSetIfChanged(ref _subsonicPassword, value);
    }

    public string SubsonicStatus
    {
        get => _subsonicStatus;
        set => this.RaiseAndSetIfChanged(ref _subsonicStatus, value);
    }

    public ReactiveCommand<System.Reactive.Unit, System.Reactive.Unit> ApplySubsonicCommand { get; }

    // ── AudioMuse ─────────────────────────────────────────────────────────────

    public string AudioMuseUrl
    {
        get => _audioMuseUrl;
        set => this.RaiseAndSetIfChanged(ref _audioMuseUrl, value);
    }

    public string AudioMuseApiToken
    {
        get => _audioMuseApiToken;
        set => this.RaiseAndSetIfChanged(ref _audioMuseApiToken, value);
    }

    public string AudioMuseAiProvider
    {
        get => _audioMuseAiProvider;
        set => this.RaiseAndSetIfChanged(ref _audioMuseAiProvider, value);
    }

    public string AudioMuseAiModel
    {
        get => _audioMuseAiModel;
        set => this.RaiseAndSetIfChanged(ref _audioMuseAiModel, value);
    }

    public string AudioMuseOllamaServerUrl
    {
        get => _audioMuseOllamaServerUrl;
        set => this.RaiseAndSetIfChanged(ref _audioMuseOllamaServerUrl, value);
    }

    public ReactiveCommand<System.Reactive.Unit, System.Reactive.Unit> SaveAudioMuseCommand { get; }

    public ReactiveCommand<System.Reactive.Unit, System.Reactive.Unit> ToggleApiTokenVisibilityCommand { get; }

    public bool IsApiTokenVisible
    {
        get => _isApiTokenVisible;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isApiTokenVisible, value);
            this.RaisePropertyChanged(nameof(ApiTokenPasswordChar));
            this.RaisePropertyChanged(nameof(ApiTokenToggleIconKind));
        }
    }

    // '\0' disables masking in Avalonia's TextBox.
    public char ApiTokenPasswordChar => _isApiTokenVisible ? '\0' : '•';

    public MaterialIconKind ApiTokenToggleIconKind => _isApiTokenVisible ? MaterialIconKind.EyeOff : MaterialIconKind.Eye;

    public override Task InitialiseAsync()
    {
        IsApiTokenVisible = false;
        _messageBus.Publish(new SubsonicServerStateRequestedEvent());
        return Task.CompletedTask;
    }

    private void ToggleApiTokenVisibility() => IsApiTokenVisible = !IsApiTokenVisible;

    private void SaveAudioMuse()
    {
        _messageBus.Publish(new AudioMuseSettingsChangedEvent(_audioMuseUrl, _audioMuseApiToken, _audioMuseAiProvider, _audioMuseAiModel, _audioMuseOllamaServerUrl));
    }

    private void ApplySubsonic()
    {
        _messageBus.Publish(new SubsonicServerSettingsChangedEvent(
            _subsonicEnabled,
            _subsonicPort,
            _subsonicUsername,
            _subsonicPassword));

        SubsonicStatus = _subsonicEnabled ? "Applying…" : "Stopping…";
    }

    private void OnServerStateChanged(SubsonicServerStateChangedEvent e)
    {
        SubsonicStatus = e.State switch
        {
            SubsonicServerState.Running => $"Running on port {_subsonicPort}",
            SubsonicServerState.Stopped => "Stopped",
            SubsonicServerState.Starting => "Starting…",
            SubsonicServerState.Failed => $"Failed: {e.ErrorMessage}",
            _ => string.Empty
        };
    }

    private sealed class NullMessageBus : IMemoryMessageBus
    {
        public void Subscribe<T>(Action<T> handler)
        {
        }

        public void SubscribeAsync<T>(Func<T, Task> handler)
        {
        }

        public void Publish<T>(T domainEvent) where T : class
        {
        }
    }
}
