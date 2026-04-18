// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Disposables;
using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Avalonia.Threading;
using Material.Icons;
using ReactiveUI;

namespace Audora.UI.Editors;

public class SettingsEditorViewModel : EditorViewModel
{
    private readonly IMemoryMessageBus _messageBus;

    private readonly HttpClient _verifyHttp = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly VuMeterSettings _vuMeterSettings;
    private string _audioMuseAiModel;
    private string _audioMuseAiProvider;
    private string _audioMuseApiToken;
    private string _audioMuseOllamaServerUrl;

    // AudioMuse fields
    private string _audioMuseUrl;
    private bool _isApiTokenVisible;
    private bool _isVerifying;
    private bool _pinkNoiseCorrection;

    // Remote API fields
    private bool _remoteApiEnabled;
    private int _remoteApiPort;
    private string _remoteApiStatus = string.Empty;

    // Subsonic fields
    private bool _subsonicEnabled;
    private string _subsonicPassword;
    private int _subsonicPort;
    private string _subsonicStatus = string.Empty;
    private string _subsonicUsername;

    // Designer constructor
    public SettingsEditorViewModel() : this(new NullMessageBus(), new VuMeterSettings(), new SubsonicSettings(),
        new AudioMuseSettings(), new RemoteApiSettings())
    {
    }

    public SettingsEditorViewModel(
        IMemoryMessageBus messageBus,
        VuMeterSettings vuMeterSettings,
        SubsonicSettings subsonicSettings,
        AudioMuseSettings audioMuseSettings,
        RemoteApiSettings remoteApiSettings)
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

        _remoteApiEnabled = remoteApiSettings.Enabled;
        _remoteApiPort = remoteApiSettings.Port;

        ApplySubsonicCommand = ReactiveCommand.Create(ApplySubsonic);
        SaveAudioMuseCommand = ReactiveCommand.Create(SaveAudioMuse);
        ToggleApiTokenVisibilityCommand = ReactiveCommand.Create(ToggleApiTokenVisibility);
        VerifyAudioMuseCommand = ReactiveCommand.CreateFromTask(VerifyAudioMuseAsync);
        ApplyRemoteApiCommand = ReactiveCommand.Create(ApplyRemoteApi);

        _ = messageBus.Subscribe<SubsonicServerStateChangedEvent>(OnServerStateChanged);
        _ = messageBus.Subscribe<RemoteApiStateChangedEvent>(OnRemoteApiStateChanged);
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

    public ReactiveCommand<Unit, Unit> ApplySubsonicCommand { get; }

    // ── Remote API ────────────────────────────────────────────────────────────

    public bool RemoteApiEnabled
    {
        get => _remoteApiEnabled;
        set => this.RaiseAndSetIfChanged(ref _remoteApiEnabled, value);
    }

    public int RemoteApiPort
    {
        get => _remoteApiPort;
        set => this.RaiseAndSetIfChanged(ref _remoteApiPort, value);
    }

    public string RemoteApiStatus
    {
        get => _remoteApiStatus;
        set => this.RaiseAndSetIfChanged(ref _remoteApiStatus, value);
    }

    public ReactiveCommand<Unit, Unit> ApplyRemoteApiCommand { get; }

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

    public ReactiveCommand<Unit, Unit> SaveAudioMuseCommand { get; }

    public ReactiveCommand<Unit, Unit> ToggleApiTokenVisibilityCommand { get; }

    public ReactiveCommand<Unit, Unit> VerifyAudioMuseCommand { get; }

    public bool IsVerifying
    {
        get => _isVerifying;
        private set => this.RaiseAndSetIfChanged(ref _isVerifying, value);
    }

    public ObservableCollection<VerificationCheck> VerificationChecks { get; } = [];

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

    public MaterialIconKind ApiTokenToggleIconKind =>
        _isApiTokenVisible ? MaterialIconKind.EyeOff : MaterialIconKind.Eye;

    public override Task InitialiseAsync()
    {
        IsApiTokenVisible = false;
        _messageBus.Publish(new SubsonicServerStateRequestedEvent());
        return Task.CompletedTask;
    }

    private void ToggleApiTokenVisibility()
    {
        IsApiTokenVisible = !IsApiTokenVisible;
    }

    private void SaveAudioMuse()
    {
        _messageBus.Publish(new AudioMuseSettingsChangedEvent(_audioMuseUrl, _audioMuseApiToken, _audioMuseAiProvider,
            _audioMuseAiModel, _audioMuseOllamaServerUrl));
    }

    private void ApplyRemoteApi()
    {
        _messageBus.Publish(new RemoteApiSettingsChangedEvent(_remoteApiEnabled, _remoteApiPort));
        RemoteApiStatus = _remoteApiEnabled ? $"Applying on port {_remoteApiPort}…" : "Stopping…";
    }

    private void OnRemoteApiStateChanged(RemoteApiStateChangedEvent e)
    {
        RemoteApiStatus = e.Running ? $"Running on port {e.Port}" : "Stopped";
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

    private async Task VerifyAudioMuseAsync()
    {
        Dispatcher.UIThread.Invoke(() => VerificationChecks.Clear());
        IsVerifying = true;

        try
        {
            var baseUrl = _audioMuseUrl.TrimEnd('/');

            // ── Step 1: AudioMuse reachable ───────────────────────────────────
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var r = await _verifyHttp.GetAsync(baseUrl, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                AddCheck("AudioMuse reachable", true, $"HTTP {(int)r.StatusCode}");
            }
            catch (Exception ex)
            {
                var msg = ex is TaskCanceledException ? "Timed out" : "Connection refused — check the URL";
                AddCheck("AudioMuse reachable", false, msg);
            }

            // ── Step 2: Ollama reachable from host ────────────────────────────
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var r = await _verifyHttp.GetAsync("http://localhost:11434/api/tags",
                    HttpCompletionOption.ResponseContentRead, cts.Token);

                if (r.IsSuccessStatusCode)
                {
                    AddCheck("Ollama reachable", true, "Running on localhost:11434");

                    // ── Step 4: Model loaded ──────────────────────────────────
                    var model = _audioMuseAiModel?.Trim() ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(model))
                    {
                        var json = await r.Content.ReadAsStringAsync();
                        if (json.Contains($"\"{model}\"") || json.Contains($"{model}:"))
                        {
                            AddCheck($"Model '{model}' loaded", true, "Found in Ollama");
                        }
                        else
                        {
                            AddCheck($"Model '{model}' loaded", false,
                                $"Not found — run: docker exec audiomuse-ollama ollama pull {model}");
                        }
                    }
                }
                else
                {
                    AddCheck("Ollama reachable", false, $"HTTP {(int)r.StatusCode}");
                }
            }
            catch (Exception ex)
            {
                var msg = ex is TaskCanceledException
                    ? "Timed out — is Ollama running?"
                    : "Cannot connect to localhost:11434 — check Docker port mapping";
                AddCheck("Ollama reachable", false, msg);
            }
        }
        finally
        {
            IsVerifying = false;
        }
    }

    private void AddCheck(string label, bool passed, string detail)
    {
        Dispatcher.UIThread.InvokeAsync(() => VerificationChecks.Add(new VerificationCheck(label, passed, detail)));
    }

    private sealed class NullMessageBus : IMemoryMessageBus
    {
        public IDisposable Subscribe<T>(Action<T> handler)
        {
            return Disposable.Empty;
        }

        public IDisposable SubscribeAsync<T>(Func<T, Task> handler)
        {
            return Disposable.Empty;
        }

        public void Publish<T>(T domainEvent) where T : class
        {
        }
    }
}

public sealed class VerificationCheck
{
    public VerificationCheck(string label, bool passed, string detail)
    {
        Label = label;
        Passed = passed;
        Detail = detail;
    }

    public string Label { get; }
    public bool Passed { get; }
    public string Detail { get; }
}