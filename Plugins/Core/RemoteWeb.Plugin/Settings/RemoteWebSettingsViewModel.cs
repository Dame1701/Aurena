// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using System.Net;
using System.Reactive;
using System.Reactive.Linq;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.UI.Common;
using Aurena.UI.Editors;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;
using RemoteWeb.Plugin.Certificates;
using RemoteWeb.Plugin.Events;
using Serilog;

namespace RemoteWeb.Plugin;

internal sealed class RemoteWebSettingsViewModel : NetworkedSettingsSectionViewModel
{
    private readonly IEmailService _emailService;
    private readonly IMemoryMessageBus _messageBus;
    private bool _isCertificatePasswordVisible;
    private string _remoteApiCaCertificatePath = string.Empty;
    private string _remoteApiCaEmailRecipient = string.Empty;
    private string _remoteApiCertificatePassword;
    private string _remoteApiCertificatePath;
    private bool _remoteApiHttpsEnabled;
    private int _remoteApiPort;

    public RemoteWebSettingsViewModel(
        IMemoryMessageBus messageBus, RemoteWebSettings settings, IEmailService emailService) : base(settings.Enabled, messageBus: messageBus)
    {
        _messageBus = messageBus;
        _emailService = emailService;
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

        EmailCaCertificateCommand = ReactiveCommand.CreateFromTask(EmailCaCertificateAsync);
        ToggleCertificatePasswordVisibilityCommand = ReactiveCommand.Create(ToggleCertificatePasswordVisibility);
        ClearCertificateCommand = ReactiveCommand.Create(ClearCertificate);
        BrowseCertCommand = ReactiveCommand.CreateFromTask(BrowseCertAsync);
        GenerateCertCommand = ReactiveCommand.CreateFromTask(GenerateCertAsync);
        ShowConnectCommand = ReactiveCommand.CreateFromTask(ShowConnectAsync);

        // Delivery marshalled to the UI thread: the handler rebuilds the checks list, which is UI-bound.
        SubscribeOnUi<RemoteWebStateChangedEvent>(OnRemoteWebStateChanged);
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

    // True only while the server is actually listening — gates the "connect a device" QR button, which
    // is meaningless (nothing to connect to) unless Remote Web is enabled, applied, and running.
    public bool IsRemoteWebRunning
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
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

    public ReactiveCommand<Unit, Unit> BrowseCertCommand { get; }
    public ReactiveCommand<Unit, Unit> ClearCertificateCommand { get; }
    public ReactiveCommand<Unit, Unit> EmailCaCertificateCommand { get; }
    public ReactiveCommand<Unit, Unit> GenerateCertCommand { get; }
    public ReactiveCommand<Unit, Unit> ShowConnectCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleCertificatePasswordVisibilityCommand { get; }

    public override SettingsSectionCategory Category => SettingsSectionCategory.Connectivity;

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

    // Persist: publish the settings-changed event (which restarts/stops the server). The server then pushes
    // its state back, rebuilding the checks — Save's verify step also asks for that state explicitly.
    protected override void Persist()
        => _messageBus.Publish(new RemoteWebSettingsChangedEvent(
            IsEnabled,
            _remoteApiPort,
            _remoteApiHttpsEnabled,
            _remoteApiCertificatePath.NullIfBlank(),
            _remoteApiCertificatePassword.NullIfBlank()));

    // The server is push-based: ask it for its current state and let OnRemoteWebStateChanged rebuild the checks.
    protected override Task PerformChecksAsync()
    {
        _messageBus.Publish(new RemoteWebStateRequestedEvent());
        return Task.CompletedTask;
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
                AddCheck("CA certificate", true, $"Sent to {_remoteApiCaEmailRecipient}");
            }
            catch (Exception ex)
            {
                AddCheck("CA certificate", false, $"Not sent. {FriendlyError.Describe(ex)}");
                Log.Logger.Error(ex, "Sending the CA certificate to {Recipient} failed", _remoteApiCaEmailRecipient);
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

    // Delivered on the UI thread (SubscribeOnUi). Rebuild the single server check from the pushed state.
    private void OnRemoteWebStateChanged(RemoteWebStateChangedEvent e)
    {
        IsRemoteWebRunning = e.Running;
        IsVerifying = false;
        Checks.Clear();
        switch (e)
        {
            case { Running: true }:
                Checks.Add(new VerificationCheck("Remote Web server", true, $"Running on port {e.Port}"));
                break;
            case { ErrorMessage: not null and var msg }:
                Checks.Add(new VerificationCheck("Remote Web server", false, $"Error: {msg}"));
                break;
        }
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
            AddCheck("Certificate", true, $"Generated in {folderPath}");
        }
        catch (Exception ex)
        {
            AddCheck("Certificate", false, $"Not created. {FriendlyError.Describe(ex)}");
            Log.Logger.Error(ex, "Generating a certificate in {Folder} failed", folderPath);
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