// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;

namespace Aurena.UI.Editors;

internal class SmtpSettingsViewModel : ViewModelBase
{
    private readonly IEmailService _emailService;
    private readonly IMemoryMessageBus _messageBus;
    private bool _isSmtpPasswordVisible;
    private bool _smtpEnabled;
    private string _smtpFromAddress = string.Empty;
    private string _smtpFromName = string.Empty;
    private string _smtpHost = string.Empty;
    private string _smtpPassword = string.Empty;
    private int _smtpPort;
    private string _smtpStatus = string.Empty;
    private bool _smtpStatusIsError;
    private string _smtpUsername = string.Empty;

    public SmtpSettingsViewModel() : this(DesignStubs.MessageBus, new SmtpSettings(), DesignStubs.EmailService)
    {
    }

    public SmtpSettingsViewModel(IMemoryMessageBus messageBus, SmtpSettings settings, IEmailService emailService)
    {
        _messageBus = messageBus;
        _emailService = emailService;
        _smtpEnabled = settings.Enabled;
        _smtpHost = settings.Host;
        _smtpPort = settings.Port;
        _smtpUsername = settings.Username;
        _smtpPassword = settings.Password;
        _smtpFromName = settings.FromName;
        _smtpFromAddress = settings.FromAddress;

        ApplySmtpCommand = ReactiveCommand.Create(ApplySmtp);
        TestSmtpCommand = ReactiveCommand.CreateFromTask(TestSmtpAsync);
        ToggleSmtpPasswordVisibilityCommand = ReactiveCommand.Create(ToggleSmtpPasswordVisibility);
    }

    public bool SmtpEnabled
    {
        get => _smtpEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _smtpEnabled, value);
            // Toggling off greys out the Apply button with the rest of the section, so persist
            // immediately — otherwise the disabled state could never be applied.
            OnFeatureToggled(value, ApplySmtpCommand);
        }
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

    public IconDescriptor SmtpPasswordToggleIconKind =>
        _isSmtpPasswordVisible ? PackIconPhosphorIconsKind.EyeSlash : PackIconPhosphorIconsKind.Eye;

    public ReactiveCommand<Unit, Unit> ApplySmtpCommand { get; }
    public ReactiveCommand<Unit, Unit> TestSmtpCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleSmtpPasswordVisibilityCommand { get; }

    public void Initialise()
    {
        IsSmtpPasswordVisible = false;
    }

    private void ToggleSmtpPasswordVisibility()
    {
        IsSmtpPasswordVisible = !IsSmtpPasswordVisible;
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
            await _emailService.SendAsync(_smtpFromAddress, "Aurena SMTP Test",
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
}