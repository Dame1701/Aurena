// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics;
using System.Net;
using System.Reactive;
using System.Reactive.Linq;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.UI.Certificates;
using Aurena.UI.Icons;
using Material.Icons;
using ReactiveUI;

namespace Aurena.UI.Editors;

internal class RemoteApiSettingsViewModel : ReactiveObject
{
    private readonly IEmailService _emailService;
    private readonly IMemoryMessageBus _messageBus;
    private bool _isCertificatePasswordVisible;
    private string _remoteApiCaCertificatePath = string.Empty;
    private string _remoteApiCaEmailRecipient = string.Empty;
    private string _remoteApiCertificatePassword = string.Empty;
    private string _remoteApiCertificatePath = string.Empty;
    private bool _remoteApiEnabled;
    private bool _remoteApiHttpsEnabled;
    private int _remoteApiPort;
    private string _remoteApiStatus = string.Empty;
    private bool _remoteApiStatusIsError;

    public RemoteApiSettingsViewModel() : this(DesignStubs.MessageBus, new RemoteApiSettings(),
        DesignStubs.EmailService)
    {
    }

    public RemoteApiSettingsViewModel(IMemoryMessageBus messageBus, RemoteApiSettings settings,
        IEmailService emailService)
    {
        _messageBus = messageBus;
        _emailService = emailService;
        _remoteApiEnabled = settings.Enabled;
        _remoteApiPort = settings.Port;
        _remoteApiHttpsEnabled = settings.HttpsEnabled;
        _remoteApiCertificatePath = settings.CertificatePath ?? string.Empty;
        _remoteApiCertificatePassword = settings.CertificatePassword ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(_remoteApiCertificatePath))
        {
            var caCertPath = Path.Combine(
                Path.GetDirectoryName(_remoteApiCertificatePath)!, "aurena-ca.crt");
            if (File.Exists(caCertPath))
            {
                _remoteApiCaCertificatePath = caCertPath;
            }
        }

        ApplyRemoteApiCommand = ReactiveCommand.Create(ApplyRemoteApi);
        EmailCaCertificateCommand = ReactiveCommand.CreateFromTask(EmailCaCertificateAsync);
        ToggleCertificatePasswordVisibilityCommand = ReactiveCommand.Create(ToggleCertificatePasswordVisibility);
        ClearCertificateCommand = ReactiveCommand.Create(ClearCertificate);
        BrowseCertCommand = ReactiveCommand.CreateFromTask(BrowseCertAsync);
        GenerateCertCommand = ReactiveCommand.CreateFromTask(GenerateCertAsync);

        messageBus.Subscribe<RemoteApiStateChangedEvent>(OnRemoteApiStateChanged).BindToApplicationLifetime();
    }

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

    public IconDescriptor CertificatePasswordToggleIconKind =>
        _isCertificatePasswordVisible ? MaterialIconKind.EyeOff : MaterialIconKind.Eye;

    public string RemoteApiCaEmailRecipient
    {
        get => _remoteApiCaEmailRecipient;
        set => this.RaiseAndSetIfChanged(ref _remoteApiCaEmailRecipient, value);
    }

    public Interaction<Unit, string?> BrowseCertInteraction { get; } = new();
    public Interaction<Unit, string?> SelectCertFolderInteraction { get; } = new();
    public Interaction<string, bool> ConfirmOverwriteInteraction { get; } = new();

    public ReactiveCommand<Unit, Unit> ApplyRemoteApiCommand { get; }
    public ReactiveCommand<Unit, Unit> BrowseCertCommand { get; }
    public ReactiveCommand<Unit, Unit> ClearCertificateCommand { get; }
    public ReactiveCommand<Unit, Unit> EmailCaCertificateCommand { get; }
    public ReactiveCommand<Unit, Unit> GenerateCertCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleCertificatePasswordVisibilityCommand { get; }

    public void Initialise()
    {
        _messageBus.Publish(new RemoteApiStateRequestedEvent());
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

        const string subject = "Aurena CA Certificate";
        var hostname = Dns.GetHostName();
        var webUiUrl = $"https://{hostname}.local:{_remoteApiPort}/player";
        var body =
            $"Please install the attached certificate on your device to allow HTTPS connections to Aurena.\n\n" +
            $"Once installed, open the Aurena web UI at:\n{webUiUrl}";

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

        var fileUri = new Uri(_remoteApiCaCertificatePath).AbsoluteUri;
        if (TryStart("thunderbird", $"-compose \"subject='{subject}',body='{body}',attachment='{fileUri}'\""))
        {
            return;
        }

        TryStart("xdg-open",
            $"mailto:?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}");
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

    private async Task BrowseCertAsync()
    {
        var pfxPath = await BrowseCertInteraction.Handle(Unit.Default);
        if (pfxPath is null)
        {
            return;
        }

        RemoteApiCertificatePath = pfxPath;
        var caCertPath = Path.Combine(Path.GetDirectoryName(pfxPath)!, "aurena-ca.crt");
        if (File.Exists(caCertPath))
        {
            RemoteApiCaCertificatePath = caCertPath;
        }
    }

    private async Task GenerateCertAsync()
    {
        var folderPath = await SelectCertFolderInteraction.Handle(Unit.Default);
        if (folderPath is null)
        {
            return;
        }

        var caExists = File.Exists(Path.Combine(folderPath, "aurena-ca.crt"));
        var pfxExists = File.Exists(Path.Combine(folderPath, "aurena-server.pfx"));

        if (caExists || pfxExists)
        {
            var message = (caExists, pfxExists) switch
            {
                (true, true) =>
                    "aurena-ca.crt and aurena-server.pfx already exist in this folder and will be overwritten. Continue?",
                (true, false) => "aurena-ca.crt already exists in this folder and will be overwritten. Continue?",
                _ => "aurena-server.pfx already exists in this folder and will be overwritten. Continue?"
            };

            if (!await ConfirmOverwriteInteraction.Handle(message))
            {
                return;
            }
        }

        try
        {
            var result = CertificateGenerator.Generate(
                folderPath,
                string.IsNullOrWhiteSpace(RemoteApiCertificatePassword) ? null : RemoteApiCertificatePassword);

            RemoteApiCertificatePath = result.ServerPfxPath;
            RemoteApiCaCertificatePath = result.CaCertPath;
            RemoteApiStatus = $"Certificates generated in {folderPath}";
            RemoteApiStatusIsError = false;
        }
        catch (Exception ex)
        {
            RemoteApiStatus = $"Generation failed: {ex.Message}";
            RemoteApiStatusIsError = true;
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
}