// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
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

internal class AudioMuseSettingsViewModel : ViewModelBase, ISettingsSection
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

        VerifyCommand = ReactiveCommand.CreateFromTask(VerifyAudioMuseAsync);
        ToggleApiTokenVisibilityCommand = ReactiveCommand.Create(ToggleApiTokenVisibility);
        RefreshModelsCommand = ReactiveCommand.CreateFromTask(RefreshModelsAsync);
    }

    // The section auto-saves: every settings-bearing setter persists on change (text boxes commit on
    // focus-loss). Verifying the connection is a separate, explicit action — the Test button — that probes
    // the already-saved values.
    public bool AudioMuseEnabled
    {
        get => _audioMuseEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _audioMuseEnabled, value);
            Persist();
            // Only ever reach out to Ollama while enabled: populate the model suggestions when switched on,
            // drop them (and any stale verification results) when off.
            if (value)
            {
                RefreshModelsCommand.Execute().Subscribe();
            }
            else
            {
                AvailableModels.Clear();
                VerificationChecks.Clear();
            }
        }
    }

    public string AudioMuseUrl
    {
        get => _audioMuseUrl;
        set
        {
            this.RaiseAndSetIfChanged(ref _audioMuseUrl, value);
            Persist();
        }
    }

    public string AudioMuseApiToken
    {
        get => _audioMuseApiToken;
        set
        {
            this.RaiseAndSetIfChanged(ref _audioMuseApiToken, value);
            Persist();
        }
    }

    public string AudioMuseAiProvider
    {
        get => _audioMuseAiProvider;
        set
        {
            this.RaiseAndSetIfChanged(ref _audioMuseAiProvider, value);
            Persist();
        }
    }

    public string AudioMuseAiModel
    {
        get => _audioMuseAiModel;
        set
        {
            this.RaiseAndSetIfChanged(ref _audioMuseAiModel, value);
            Persist();
        }
    }

    public string AudioMuseOllamaServerUrl
    {
        get => _audioMuseOllamaServerUrl;
        set
        {
            this.RaiseAndSetIfChanged(ref _audioMuseOllamaServerUrl, value);
            Persist();
        }
    }

    public ReactiveCommand<Unit, Unit> VerifyCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleApiTokenVisibilityCommand { get; }
    public ReactiveCommand<Unit, Unit> RefreshModelsCommand { get; }

    // Installed Ollama models, so the model box can suggest what is actually pulled. Only meaningful when the
    // provider is OLLAMA; for other providers it simply stays empty and the box behaves as free text.
    public ObservableCollection<string> AvailableModels { get; } = [];

    public bool IsVerifying
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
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

    public SettingsSectionCategory Category => SettingsSectionCategory.Ai;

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

    private void Persist()
    {
        _messageBus.Publish(new AudioMuseSettingsChangedEvent(
            _audioMuseEnabled, _audioMuseUrl, _audioMuseApiToken, _audioMuseAiProvider, _audioMuseAiModel,
            _audioMuseOllamaServerUrl));
    }

    // The Test button: probe the already-saved AudioMuse + Ollama endpoints and report what it finds. The
    // button lives inside the section's enabled-only content, so this only runs while AudioMuse is on.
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