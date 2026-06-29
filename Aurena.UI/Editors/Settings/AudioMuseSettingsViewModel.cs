// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI.Icons;
using Aurena.UI.Threading;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;

namespace Aurena.UI.Editors;

internal class AudioMuseSettingsViewModel : ReactiveObject
{
    private readonly IDispatcher _dispatcher;
    private readonly IMemoryMessageBus _messageBus;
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
    private bool _isVerifying;

    public AudioMuseSettingsViewModel() : this(DesignStubs.MessageBus, new AudioMuseSettings(), Dispatcher.UIThread)
    {
    }

    public AudioMuseSettingsViewModel(IMemoryMessageBus messageBus, AudioMuseSettings settings, IDispatcher dispatcher)
    {
        _messageBus = messageBus;
        _dispatcher = dispatcher;
        _audioMuseUrl = settings.Url;
        _audioMuseApiToken = settings.ApiToken;
        _audioMuseAiProvider = settings.AiProvider;
        _audioMuseAiModel = settings.AiModel;
        _audioMuseOllamaServerUrl = settings.OllamaServerUrl;

        SaveAudioMuseCommand = ReactiveCommand.Create(SaveAudioMuse);
        ToggleApiTokenVisibilityCommand = ReactiveCommand.Create(ToggleApiTokenVisibility);
        VerifyAudioMuseCommand = ReactiveCommand.CreateFromTask(VerifyAudioMuseAsync);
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

    public IconDescriptor ApiTokenToggleIconKind =>
        _isApiTokenVisible ? PackIconPhosphorIconsKind.EyeSlash : PackIconPhosphorIconsKind.Eye;

    public void Initialise()
    {
        IsApiTokenVisible = false;
    }

    private void ToggleApiTokenVisibility()
    {
        IsApiTokenVisible = !IsApiTokenVisible;
    }

    private void SaveAudioMuse()
    {
        _messageBus.Publish(new AudioMuseSettingsChangedEvent(
            _audioMuseUrl, _audioMuseApiToken, _audioMuseAiProvider, _audioMuseAiModel, _audioMuseOllamaServerUrl));
    }

    private async Task VerifyAudioMuseAsync()
    {
        await _dispatcher.InvokeAsync(() => VerificationChecks.Clear());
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
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var r = await _verifyHttp.GetAsync("http://localhost:11434/api/tags",
                    HttpCompletionOption.ResponseContentRead, cts.Token);

                if (r.IsSuccessStatusCode)
                {
                    AddCheck("Ollama reachable", true, "Running on localhost:11434");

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
        _dispatcher.InvokeAsync(() => VerificationChecks.Add(new VerificationCheck(label, passed, detail)));
    }
}