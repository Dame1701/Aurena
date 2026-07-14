// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI.Icons;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;

namespace Aurena.UI.Editors;

internal class AudioMuseSettingsViewModel : ViewModelBase
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly OllamaModelCatalog _modelCatalog;
    private readonly HttpClient _verifyHttp = new()
    {
        Timeout = TimeSpan.FromSeconds(10)
    };
    private string _audioMuseAiModel;
    private string _audioMuseAiProvider;
    private string _audioMuseApiToken;
    private bool _audioMuseEnabled;
    private string _audioMuseOllamaServerUrl;
    private string _audioMuseUrl;
    private bool _isApiTokenVisible;
    private bool _isVerifying;

    public AudioMuseSettingsViewModel()
        : this(DesignStubs.MessageBus, new AudioMuseSettings(), new OllamaModelCatalog(), Dispatcher.UIThread)
    {
    }

    public AudioMuseSettingsViewModel(IMemoryMessageBus messageBus, AudioMuseSettings settings,
        OllamaModelCatalog modelCatalog, IDispatcher dispatcher)
        : base(dispatcher)
    {
        _messageBus = messageBus;
        _modelCatalog = modelCatalog;
        _audioMuseEnabled = settings.Enabled;
        _audioMuseUrl = settings.Url;
        _audioMuseApiToken = settings.ApiToken;
        _audioMuseAiProvider = settings.AiProvider;
        _audioMuseAiModel = settings.AiModel;
        _audioMuseOllamaServerUrl = settings.OllamaServerUrl;

        SaveAudioMuseCommand = ReactiveCommand.CreateFromTask(SaveAudioMuseAsync);
        ToggleApiTokenVisibilityCommand = ReactiveCommand.Create(ToggleApiTokenVisibility);
        RefreshModelsCommand = ReactiveCommand.CreateFromTask(RefreshModelsAsync);
    }

    public bool AudioMuseEnabled
    {
        get => _audioMuseEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _audioMuseEnabled, value);
            // Persist on toggle-off (the Save button greys out with the section), and only ever reach out
            // to Ollama while enabled: populate the model suggestions when switched on, drop them when off.
            OnFeatureToggled(value, SaveAudioMuseCommand,
                onEnabled: () => RefreshModelsCommand.Execute().Subscribe(),
                onDisabled: AvailableModels.Clear);
        }
    }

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
    public ReactiveCommand<Unit, Unit> RefreshModelsCommand { get; }

    // Installed Ollama models, so the model box can suggest what is actually pulled. Only meaningful when the
    // provider is OLLAMA; for other providers it simply stays empty and the box behaves as free text.
    public ObservableCollection<string> AvailableModels { get; } = [];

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

    public IconDescriptor ApiTokenToggleIconKind =>
        _isApiTokenVisible ? PackIconPhosphorIconsKind.EyeSlash : PackIconPhosphorIconsKind.Eye;

    // The Ollama base URL this section targets: the explicit override if set, else the local default. AudioMuse
    // itself may run in Docker, but the model list is fetched directly from Ollama by the desktop app.
    private string OllamaEndpoint =>
        string.IsNullOrWhiteSpace(_audioMuseOllamaServerUrl) ? "http://localhost:11434" : _audioMuseOllamaServerUrl;

    public void Initialise()
    {
        IsApiTokenVisible = false;
        // Skip the Ollama round-trip entirely while AudioMuse is disabled — the section contacts nothing.
        if (_audioMuseEnabled)
        {
            RefreshModelsCommand.Execute().Subscribe();
        }
    }

    private void ToggleApiTokenVisibility()
    {
        IsApiTokenVisible = !IsApiTokenVisible;
    }

    // Save both persists the settings and runs the connection checks, so the results reflect exactly what was
    // just saved without a separate button to press. When AudioMuse is disabled nothing should contact it, so
    // saving just persists and clears any prior results rather than probing the servers.
    private async Task SaveAudioMuseAsync()
    {
        _messageBus.Publish(new AudioMuseSettingsChangedEvent(
            _audioMuseEnabled, _audioMuseUrl, _audioMuseApiToken, _audioMuseAiProvider, _audioMuseAiModel,
            _audioMuseOllamaServerUrl));

        if (!_audioMuseEnabled)
        {
            await RunOnUi(() => VerificationChecks.Clear());
            return;
        }

        await VerifyAudioMuseAsync();
    }

    private async Task VerifyAudioMuseAsync()
    {
        await RunOnUi(() => VerificationChecks.Clear());
        IsVerifying = true;

        try
        {
            var baseUrl = _audioMuseUrl.TrimEnd('/');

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

            try
            {
                await PopulateModelsAsync();
                AddCheck("Ollama reachable", true, $"{OllamaEndpoint} — {AvailableModels.Count} model(s)");

                var model = _audioMuseAiModel?.Trim() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(model))
                {
                    if (AvailableModels.Contains(model))
                    {
                        AddCheck($"Model '{model}' loaded", true, "Found in Ollama");
                    }
                    else
                    {
                        AddCheck($"Model '{model}' loaded", false, $"Not found — run: ollama pull {model}");
                    }
                }
            }
            catch (Exception ex)
            {
                var msg = ex is TaskCanceledException
                    ? "Timed out — is Ollama running?"
                    : $"Cannot connect to {OllamaEndpoint} — check the Ollama server URL";
                AddCheck("Ollama reachable", false, msg);
            }
        }
        finally
        {
            IsVerifying = false;
        }
    }

    private async Task RefreshModelsAsync()
    {
        try
        {
            await PopulateModelsAsync();
        }
        catch
        {
            await RunOnUi(() => AvailableModels.Clear());
        }
    }

    private async Task PopulateModelsAsync()
    {
        var models = await _modelCatalog.ListModelsAsync(OllamaEndpoint);
        await RunOnUi(() =>
        {
            AvailableModels.Clear();
            foreach (var model in models)
            {
                AvailableModels.Add(model.Name);
            }
        });
    }

    private void AddCheck(string label, bool passed, string detail)
    {
        RunOnUi(() => VerificationChecks.Add(new VerificationCheck(label, passed, detail)));
    }
}