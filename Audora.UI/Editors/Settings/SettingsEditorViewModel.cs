// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net;
using System.Reactive;
using System.Reactive.Disposables;
using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Services;
using Avalonia.Threading;
using Material.Icons;
using ReactiveUI;

namespace Audora.UI.Editors;

public class SettingsEditorViewModel : EditorViewModel
{
    private readonly IEmailService _emailService;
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
    private bool _isCertificatePasswordVisible;
    private bool _isSmtpPasswordVisible;
    private bool _isVerifying;
    private bool _pinkNoiseCorrection;
    private string _remoteApiCaCertificatePath = string.Empty;
    private string _remoteApiCaEmailRecipient = string.Empty;
    private string _remoteApiCertificatePassword = string.Empty;
    private string _remoteApiCertificatePath = string.Empty;

    // Remote API fields
    private bool _remoteApiEnabled;
    private bool _remoteApiHttpsEnabled;
    private int _remoteApiPort;
    private string _remoteApiStatus = string.Empty;
    private bool _remoteApiStatusIsError;

    // SMTP fields
    private bool _smtpEnabled;
    private string _smtpFromAddress = string.Empty;
    private string _smtpFromName = string.Empty;
    private string _smtpHost = string.Empty;
    private string _smtpPassword = string.Empty;
    private int _smtpPort;
    private string _smtpStatus = string.Empty;
    private bool _smtpStatusIsError;
    private string _smtpUsername = string.Empty;

    // Subsonic fields
    private bool _subsonicEnabled;
    private string _subsonicPassword;
    private int _subsonicPort;
    private string _subsonicStatus = string.Empty;
    private string _subsonicUsername;

    // Designer constructor
    public SettingsEditorViewModel() : this(new NullMessageBus(), new VuMeterSettings(), new SubsonicSettings(),
        new AudioMuseSettings(), new RemoteApiSettings(), new SmtpSettings(), new NullEmailService())
    {
    }

    public SettingsEditorViewModel(
        IMemoryMessageBus messageBus,
        VuMeterSettings vuMeterSettings,
        SubsonicSettings subsonicSettings,
        AudioMuseSettings audioMuseSettings,
        RemoteApiSettings remoteApiSettings,
        SmtpSettings smtpSettings,
        IEmailService emailService)
    {
        _messageBus = messageBus;
        _emailService = emailService;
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
        _remoteApiHttpsEnabled = remoteApiSettings.HttpsEnabled;
        _remoteApiCertificatePath = remoteApiSettings.CertificatePath ?? string.Empty;
        _remoteApiCertificatePassword = remoteApiSettings.CertificatePassword ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(_remoteApiCertificatePath))
        {
            var caCertPath = Path.Combine(
                Path.GetDirectoryName(_remoteApiCertificatePath)!, "audora-ca.crt");
            if (File.Exists(caCertPath))
            {
                _remoteApiCaCertificatePath = caCertPath;
            }
        }

        _smtpEnabled = smtpSettings.Enabled;
        _smtpHost = smtpSettings.Host;
        _smtpPort = smtpSettings.Port;
        _smtpUsername = smtpSettings.Username;
        _smtpPassword = smtpSettings.Password;
        _smtpFromName = smtpSettings.FromName;
        _smtpFromAddress = smtpSettings.FromAddress;

        ApplySubsonicCommand = ReactiveCommand.Create(ApplySubsonic);
        SaveAudioMuseCommand = ReactiveCommand.Create(SaveAudioMuse);
        ToggleApiTokenVisibilityCommand = ReactiveCommand.Create(ToggleApiTokenVisibility);
        VerifyAudioMuseCommand = ReactiveCommand.CreateFromTask(VerifyAudioMuseAsync);
        ApplyRemoteApiCommand = ReactiveCommand.Create(ApplyRemoteApi);
        EmailCaCertificateCommand = ReactiveCommand.CreateFromTask(EmailCaCertificateAsync);
        ToggleCertificatePasswordVisibilityCommand = ReactiveCommand.Create(ToggleCertificatePasswordVisibility);
        ClearCertificateCommand = ReactiveCommand.Create(ClearCertificate);
        ApplySmtpCommand = ReactiveCommand.Create(ApplySmtp);
        TestSmtpCommand = ReactiveCommand.CreateFromTask(TestSmtpAsync);
        ToggleSmtpPasswordVisibilityCommand = ReactiveCommand.Create(ToggleSmtpPasswordVisibility);

        _ = messageBus.Subscribe<SubsonicServerStateChangedEvent>(OnServerStateChanged);
        _ = messageBus.Subscribe<RemoteApiStateChangedEvent>(OnRemoteApiStateChanged);
        _ = messageBus.Subscribe<SmtpSettingsChangedEvent>(_ => { });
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

    public bool RemoteApiHttpsEnabled
    {
        get => _remoteApiHttpsEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _remoteApiHttpsEnabled, value);
            this.RaisePropertyChanged(nameof(ShowGenerateCertButton));
        }
    }

    public string RemoteApiCertificatePath
    {
        get => _remoteApiCertificatePath;
        set
        {
            this.RaiseAndSetIfChanged(ref _remoteApiCertificatePath, value);
            this.RaisePropertyChanged(nameof(ShowGenerateCertButton));
        }
    }

    public bool ShowGenerateCertButton =>
        _remoteApiHttpsEnabled && string.IsNullOrWhiteSpace(_remoteApiCertificatePath);

    public string RemoteApiCertificatePassword
    {
        get => _remoteApiCertificatePassword;
        set => this.RaiseAndSetIfChanged(ref _remoteApiCertificatePassword, value);
    }

    public string RemoteApiStatus
    {
        get => _remoteApiStatus;
        set => this.RaiseAndSetIfChanged(ref _remoteApiStatus, value);
    }

    public bool RemoteApiStatusIsError
    {
        get => _remoteApiStatusIsError;
        set => this.RaiseAndSetIfChanged(ref _remoteApiStatusIsError, value);
    }

    public string RemoteApiCaCertificatePath
    {
        get => _remoteApiCaCertificatePath;
        set
        {
            this.RaiseAndSetIfChanged(ref _remoteApiCaCertificatePath, value);
            this.RaisePropertyChanged(nameof(HasRemoteApiCaCertificate));
        }
    }

    public bool HasRemoteApiCaCertificate =>
        !string.IsNullOrEmpty(_remoteApiCaCertificatePath) && File.Exists(_remoteApiCaCertificatePath);

    public bool IsCertificatePasswordVisible
    {
        get => _isCertificatePasswordVisible;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isCertificatePasswordVisible, value);
            this.RaisePropertyChanged(nameof(CertificatePasswordChar));
            this.RaisePropertyChanged(nameof(CertificatePasswordToggleIconKind));
        }
    }

    public char CertificatePasswordChar => _isCertificatePasswordVisible ? '\0' : '•';

    public MaterialIconKind CertificatePasswordToggleIconKind =>
        _isCertificatePasswordVisible ? MaterialIconKind.EyeOff : MaterialIconKind.Eye;

    public ReactiveCommand<Unit, Unit> ToggleCertificatePasswordVisibilityCommand { get; }

    public ReactiveCommand<Unit, Unit> ClearCertificateCommand { get; }

    public string RemoteApiCaEmailRecipient
    {
        get => _remoteApiCaEmailRecipient;
        set => this.RaiseAndSetIfChanged(ref _remoteApiCaEmailRecipient, value);
    }

    public ReactiveCommand<Unit, Unit> ApplyRemoteApiCommand { get; }

    public ReactiveCommand<Unit, Unit> EmailCaCertificateCommand { get; }

    // ── SMTP ──────────────────────────────────────────────────────────────────

    public bool SmtpEnabled
    {
        get => _smtpEnabled;
        set => this.RaiseAndSetIfChanged(ref _smtpEnabled, value);
    }

    public string SmtpHost
    {
        get => _smtpHost;
        set => this.RaiseAndSetIfChanged(ref _smtpHost, value);
    }

    public int SmtpPort
    {
        get => _smtpPort;
        set => this.RaiseAndSetIfChanged(ref _smtpPort, value);
    }

    public string SmtpUsername
    {
        get => _smtpUsername;
        set => this.RaiseAndSetIfChanged(ref _smtpUsername, value);
    }

    public string SmtpPassword
    {
        get => _smtpPassword;
        set => this.RaiseAndSetIfChanged(ref _smtpPassword, value);
    }

    public string SmtpFromName
    {
        get => _smtpFromName;
        set => this.RaiseAndSetIfChanged(ref _smtpFromName, value);
    }

    public string SmtpFromAddress
    {
        get => _smtpFromAddress;
        set => this.RaiseAndSetIfChanged(ref _smtpFromAddress, value);
    }

    public string SmtpStatus
    {
        get => _smtpStatus;
        set => this.RaiseAndSetIfChanged(ref _smtpStatus, value);
    }

    public bool SmtpStatusIsError
    {
        get => _smtpStatusIsError;
        set => this.RaiseAndSetIfChanged(ref _smtpStatusIsError, value);
    }

    public bool IsSmtpPasswordVisible
    {
        get => _isSmtpPasswordVisible;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isSmtpPasswordVisible, value);
            this.RaisePropertyChanged(nameof(SmtpPasswordChar));
            this.RaisePropertyChanged(nameof(SmtpPasswordToggleIconKind));
        }
    }

    public char SmtpPasswordChar => _isSmtpPasswordVisible ? '\0' : '•';

    public MaterialIconKind SmtpPasswordToggleIconKind =>
        _isSmtpPasswordVisible ? MaterialIconKind.EyeOff : MaterialIconKind.Eye;

    public ReactiveCommand<Unit, Unit> ToggleSmtpPasswordVisibilityCommand { get; }

    public ReactiveCommand<Unit, Unit> ApplySmtpCommand { get; }

    public ReactiveCommand<Unit, Unit> TestSmtpCommand { get; }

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
        IsSmtpPasswordVisible = false;
        IsCertificatePasswordVisible = false;
        _messageBus.Publish(new SubsonicServerStateRequestedEvent());
        _messageBus.Publish(new RemoteApiStateRequestedEvent());
        return Task.CompletedTask;
    }

    private void ToggleApiTokenVisibility()
    {
        IsApiTokenVisible = !IsApiTokenVisible;
    }

    private void ToggleSmtpPasswordVisibility()
    {
        IsSmtpPasswordVisible = !IsSmtpPasswordVisible;
    }

    private void ToggleCertificatePasswordVisibility()
    {
        IsCertificatePasswordVisible = !IsCertificatePasswordVisible;
    }

    private void ClearCertificate()
    {
        RemoteApiCertificatePath = string.Empty;
        RemoteApiCaCertificatePath = string.Empty;
    }

    private void SaveAudioMuse()
    {
        _messageBus.Publish(new AudioMuseSettingsChangedEvent(_audioMuseUrl, _audioMuseApiToken, _audioMuseAiProvider,
            _audioMuseAiModel, _audioMuseOllamaServerUrl));
    }

    private void ApplyRemoteApi()
    {
        _messageBus.Publish(new RemoteApiSettingsChangedEvent(
            _remoteApiEnabled,
            _remoteApiPort,
            _remoteApiHttpsEnabled,
            string.IsNullOrWhiteSpace(_remoteApiCertificatePath) ? null : _remoteApiCertificatePath,
            string.IsNullOrWhiteSpace(_remoteApiCertificatePassword) ? null : _remoteApiCertificatePassword));
        RemoteApiStatus = _remoteApiEnabled ? $"Applying on port {_remoteApiPort}…" : "Stopping…";
    }

    private async Task EmailCaCertificateAsync()
    {
        if (!HasRemoteApiCaCertificate)
        {
            return;
        }

        const string subject = "Audora CA Certificate";
        var hostname = Dns.GetHostName();
        var webUiUrl = $"https://{hostname}.local:{_remoteApiPort}/player";
        var body =
            $"Please install the attached certificate on your device to allow HTTPS connections to Audora.\n\n" +
            $"Once installed, open the Audora web UI at:\n{webUiUrl}";

        if (_emailService.IsConfigured && !string.IsNullOrWhiteSpace(_remoteApiCaEmailRecipient))
        {
            try
            {
                await _emailService.SendAsync(_remoteApiCaEmailRecipient, subject, body, _remoteApiCaCertificatePath);
                RemoteApiStatus = $"CA certificate sent to {_remoteApiCaEmailRecipient}";
                RemoteApiStatusIsError = false;
            }
            catch (Exception ex)
            {
                RemoteApiStatus = $"Send failed: {ex.Message}";
                RemoteApiStatusIsError = true;
            }

            return;
        }

        // Fall back to desktop email client
        var fileUri = new Uri(_remoteApiCaCertificatePath).AbsoluteUri;
        if (TryStart("thunderbird", $"-compose \"subject='{subject}',body='{body}',attachment='{fileUri}'\""))
        {
            return;
        }

        TryStart("xdg-open",
            $"mailto:?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}");
    }

    private void ApplySmtp()
    {
        _messageBus.Publish(new SmtpSettingsChangedEvent(
            _smtpEnabled, _smtpHost, _smtpPort, _smtpUsername, _smtpPassword, _smtpFromName, _smtpFromAddress));
        SmtpStatus = "Settings saved.";
        SmtpStatusIsError = false;
    }

    private async Task TestSmtpAsync()
    {
        if (string.IsNullOrWhiteSpace(_smtpFromAddress))
        {
            SmtpStatus = "Set a From Address to send the test to.";
            SmtpStatusIsError = true;
            return;
        }

        SmtpStatus = "Sending test email…";
        SmtpStatusIsError = false;

        try
        {
            await _emailService.SendAsync(_smtpFromAddress, "Audora SMTP Test",
                "If you received this, your SMTP settings are working correctly.");
            SmtpStatus = $"Test email sent to {_smtpFromAddress}";
            SmtpStatusIsError = false;
        }
        catch (Exception ex)
        {
            SmtpStatus = $"Failed: {ex.Message}";
            SmtpStatusIsError = true;
        }
    }

    private static bool TryStart(string filename, string arguments)
    {
        try
        {
            var result = Process.Start(new ProcessStartInfo
            {
                FileName = filename,
                Arguments = arguments,
                UseShellExecute = false
            });
            return result is not null;
        }
        catch
        {
            return false;
        }
    }

    private void OnRemoteApiStateChanged(RemoteApiStateChangedEvent e)
    {
        RemoteApiStatusIsError = e.ErrorMessage is not null;
        RemoteApiStatus = e switch
        {
            { Running: true } => $"Running on port {e.Port}",
            { ErrorMessage: not null and var msg } => $"Error: {msg}",
            _ => "Stopped"
        };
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

    private sealed class NullEmailService : IEmailService
    {
        public bool IsConfigured => false;

        public Task<bool> SendAsync(string to, string subject, string body, string? attachmentPath = null,
            CancellationToken ct = default)
        {
            return Task.FromResult(false);
        }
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