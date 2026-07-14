// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics;
using System.Net;
using System.Reactive;
using System.Reactive.Linq;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;
using RemoteWeb.Plugin.Certificates;
using RemoteWeb.Plugin.Events;

namespace RemoteWeb.Plugin;

internal class RemoteWebSettingsViewModel : ViewModelBase, ISettingsSection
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
    private bool _remoteApiRunning;
    private string _remoteApiStatus = string.Empty;
    private bool _remoteApiStatusIsError;

    public RemoteWebSettingsViewModel(IMemoryMessageBus messageBus, RemoteWebSettings settings,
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

        ApplyRemoteWebCommand = ReactiveCommand.Create(ApplyRemoteWeb);
        EmailCaCertificateCommand = ReactiveCommand.CreateFromTask(EmailCaCertificateAsync);
        ToggleCertificatePasswordVisibilityCommand = ReactiveCommand.Create(ToggleCertificatePasswordVisibility);
        ClearCertificateCommand = ReactiveCommand.Create(ClearCertificate);
        BrowseCertCommand = ReactiveCommand.CreateFromTask(BrowseCertAsync);
        GenerateCertCommand = ReactiveCommand.CreateFromTask(GenerateCertAsync);
        ShowConnectCommand = ReactiveCommand.CreateFromTask(ShowConnectAsync);

        messageBus.Subscribe<RemoteWebStateChangedEvent>(OnRemoteWebStateChanged);
    }

    public bool RemoteWebEnabled
    {
        get => _remoteApiEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _remoteApiEnabled, value);
            // Toggling off greys out the Apply button with the rest of the section, so persist (and stop
            // the server) immediately — otherwise the disabled state could never be applied.
            OnFeatureToggled(value, ApplyRemoteWebCommand);
        }
    }

    public int RemoteWebPort
    {
        get => _remoteApiPort;
        set => this.RaiseAndSetIfChanged(ref _remoteApiPort, value);
    }

    public bool RemoteWebHttpsEnabled
    {
        get => _remoteApiHttpsEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _remoteApiHttpsEnabled, value);
            this.RaisePropertyChanged(nameof(ShowGenerateCertButton));
        }
    }

    public string RemoteWebCertificatePath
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

    public string RemoteWebCertificatePassword
    {
        get => _remoteApiCertificatePassword;
        set => this.RaiseAndSetIfChanged(ref _remoteApiCertificatePassword, value);
    }

    public string RemoteWebStatus
    {
        get => _remoteApiStatus;
        set => this.RaiseAndSetIfChanged(ref _remoteApiStatus, value);
    }

    public bool RemoteWebStatusIsError
    {
        get => _remoteApiStatusIsError;
        set => this.RaiseAndSetIfChanged(ref _remoteApiStatusIsError, value);
    }

    // True only while the server is actually listening — gates the "connect a device" QR button, which
    // is meaningless (nothing to connect to) unless Remote Web is enabled, applied, and running.
    public bool IsRemoteWebRunning
    {
        get => _remoteApiRunning;
        private set => this.RaiseAndSetIfChanged(ref _remoteApiRunning, value);
    }

    public string RemoteWebCaCertificatePath
    {
        get => _remoteApiCaCertificatePath;
        set
        {
            this.RaiseAndSetIfChanged(ref _remoteApiCaCertificatePath, value);
            this.RaisePropertyChanged(nameof(HasRemoteWebCaCertificate));
        }
    }

    public bool HasRemoteWebCaCertificate =>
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
        _isCertificatePasswordVisible ? PackIconPhosphorIconsKind.EyeSlash : PackIconPhosphorIconsKind.Eye;

    public string RemoteWebCaEmailRecipient
    {
        get => _remoteApiCaEmailRecipient;
        set => this.RaiseAndSetIfChanged(ref _remoteApiCaEmailRecipient, value);
    }

    public Interaction<Unit, string?> BrowseCertInteraction { get; } = new();
    public Interaction<Unit, string?> SelectCertFolderInteraction { get; } = new();
    public Interaction<string, bool> ConfirmOverwriteInteraction { get; } = new();
    public Interaction<string, Unit> ShowConnectInteraction { get; } = new();

    public ReactiveCommand<Unit, Unit> ApplyRemoteWebCommand { get; }
    public ReactiveCommand<Unit, Unit> BrowseCertCommand { get; }
    public ReactiveCommand<Unit, Unit> ClearCertificateCommand { get; }
    public ReactiveCommand<Unit, Unit> EmailCaCertificateCommand { get; }
    public ReactiveCommand<Unit, Unit> GenerateCertCommand { get; }
    public ReactiveCommand<Unit, Unit> ShowConnectCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleCertificatePasswordVisibilityCommand { get; }

    public void Initialise()
    {
        _messageBus.Publish(new RemoteWebStateRequestedEvent());
    }

    private void ToggleCertificatePasswordVisibility()
    {
        IsCertificatePasswordVisible = !IsCertificatePasswordVisible;
    }

    private async Task ShowConnectAsync()
    {
        await ShowConnectInteraction.Handle(BuildConnectUrl());
    }

    // Build the URL a phone should open. Uses the raw LAN IPv4, not the `.local` mDNS name, because
    // phones (Android especially) can't resolve `.local` — the QR/text must carry the IP to work.
    private string BuildConnectUrl()
    {
        var host = LocalNetwork.GetPrimaryLanIp()?.ToString() ?? "localhost";
        var scheme = _remoteApiHttpsEnabled ? "https" : "http";
        return $"{scheme}://{host}:{_remoteApiPort}/player";
    }

    private void ClearCertificate()
    {
        RemoteWebCertificatePath = string.Empty;
        RemoteWebCaCertificatePath = string.Empty;
    }

    private void ApplyRemoteWeb()
    {
        _messageBus.Publish(new RemoteWebSettingsChangedEvent(
            _remoteApiEnabled,
            _remoteApiPort,
            _remoteApiHttpsEnabled,
            _remoteApiCertificatePath.NullIfBlank(),
            _remoteApiCertificatePassword.NullIfBlank()));
        RemoteWebStatus = _remoteApiEnabled ? $"Applying on port {_remoteApiPort}…" : "Stopping…";
    }

    private async Task EmailCaCertificateAsync()
    {
        if (!HasRemoteWebCaCertificate)
        {
            return;
        }

        const string subject = "Aurena CA Certificate";
        // Use the LAN IP, not `{hostname}.local` — the recipient is almost always a phone, which can't
        // resolve `.local`. The generated cert carries this IP in its SAN, so HTTPS still validates.
        var host = LocalNetwork.GetPrimaryLanIp()?.ToString() ?? Dns.GetHostName();
        var webUiUrl = $"https://{host}:{_remoteApiPort}/player";
        var body =
            $"Please install the attached certificate on your device to allow HTTPS connections to Aurena.\n\n" +
            $"Once installed, open the Aurena web UI at:\n{webUiUrl}";

        if (_emailService.IsConfigured && !string.IsNullOrWhiteSpace(_remoteApiCaEmailRecipient))
        {
            try
            {
                await _emailService.SendAsync(_remoteApiCaEmailRecipient, subject, body, _remoteApiCaCertificatePath);
                RemoteWebStatus = $"CA certificate sent to {_remoteApiCaEmailRecipient}";
                RemoteWebStatusIsError = false;
            }
            catch (Exception ex)
            {
                RemoteWebStatus = $"Send failed: {ex.Message}";
                RemoteWebStatusIsError = true;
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

    private void OnRemoteWebStateChanged(RemoteWebStateChangedEvent e)
    {
        IsRemoteWebRunning = e.Running;
        RemoteWebStatusIsError = e.ErrorMessage is not null;
        RemoteWebStatus = e switch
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

        RemoteWebCertificatePath = pfxPath;
        var caCertPath = Path.Combine(Path.GetDirectoryName(pfxPath)!, "aurena-ca.crt");
        if (File.Exists(caCertPath))
        {
            RemoteWebCaCertificatePath = caCertPath;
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
                RemoteWebCertificatePassword.NullIfBlank());

            RemoteWebCertificatePath = result.ServerPfxPath;
            RemoteWebCaCertificatePath = result.CaCertPath;
            RemoteWebStatus = $"Certificates generated in {folderPath}";
            RemoteWebStatusIsError = false;
        }
        catch (Exception ex)
        {
            RemoteWebStatus = $"Generation failed: {ex.Message}";
            RemoteWebStatusIsError = true;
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