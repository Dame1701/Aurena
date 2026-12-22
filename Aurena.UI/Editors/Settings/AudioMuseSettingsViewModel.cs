// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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

internal sealed class AudioMuseSettingsViewModel : NetworkedSettingsSectionViewModel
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
    private string _audioMuseOllamaServerUrl;
    private string _audioMuseUrl;
    private bool _isApiTokenVisible;

    public AudioMuseSettingsViewModel()
        : this(DesignStubs.MessageBus, new AudioMuseSettings(), new OllamaModelCatalog(), Dispatcher.UIThread)
    {
    }

    public AudioMuseSettingsViewModel(IMemoryMessageBus messageBus, AudioMuseSettings settings,
        OllamaModelCatalog modelCatalog, IDispatcher dispatcher)
        : base(settings.Enabled, dispatcher)
    {
        _messageBus = messageBus;
        _modelCatalog = modelCatalog;
        _audioMuseUrl = settings.Url;
        _audioMuseApiToken = settings.ApiToken;
        _audioMuseAiProvider = settings.AiProvider;
        _audioMuseAiModel = settings.AiModel;
        _audioMuseOllamaServerUrl = settings.OllamaServerUrl;

        ToggleApiTokenVisibilityCommand = ReactiveCommand.Create(ToggleApiTokenVisibility);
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

    public ReactiveCommand<Unit, Unit> ToggleApiTokenVisibilityCommand { get; }

    // Installed Ollama models, so the model box can suggest what is actually pulled. Only meaningful when the
    // provider is OLLAMA; for other providers it simply stays empty and the box behaves as free text.
    public ObservableCollection<string> AvailableModels { get; } = [];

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

    public override SettingsSectionCategory Category => SettingsSectionCategory.Ai;

    public override void Initialise()
    {
        IsApiTokenVisible = false;
        base.Initialise();
    }

    protected override void Persist()
        => _messageBus.Publish(new AudioMuseSettingsChangedEvent(
            IsEnabled, _audioMuseUrl, _audioMuseApiToken, _audioMuseAiProvider, _audioMuseAiModel,
            _audioMuseOllamaServerUrl));

    // Probe the AudioMuse + Ollama endpoints and report what they do. Listing the models both confirms Ollama
    // answers and fills the model box's suggestions in one round trip.
    protected override async Task PerformChecksAsync()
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

    private void ToggleApiTokenVisibility()
    {
        IsApiTokenVisible = !IsApiTokenVisible;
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
}