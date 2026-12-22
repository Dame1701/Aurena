// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;
using Serilog;

namespace Aurena.UI.Editors;

internal class SmtpSettingsViewModel : ViewModelBase, ISettingsSection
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

        TestSmtpCommand = ReactiveCommand.CreateFromTask(TestSmtpAsync);
        ToggleSmtpPasswordVisibilityCommand = ReactiveCommand.Create(ToggleSmtpPasswordVisibility);
    }

    // The section auto-saves: every settings-bearing setter persists on change (text boxes commit on
    // focus-loss, so this is one write per edit, not one per keystroke). Turning the feature off persists
    // the disabled state the same way — there is no Save button to press.
    public bool SmtpEnabled
    {
        get => _smtpEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _smtpEnabled, value);
            Persist();
        }
    }

    public string SmtpHost
    {
        get => _smtpHost;
        set
        {
            this.RaiseAndSetIfChanged(ref _smtpHost, value);
            Persist();
        }
    }

    public int SmtpPort
    {
        get => _smtpPort;
        set
        {
            this.RaiseAndSetIfChanged(ref _smtpPort, value);
            Persist();
        }
    }

    public string SmtpUsername
    {
        get => _smtpUsername;
        set
        {
            this.RaiseAndSetIfChanged(ref _smtpUsername, value);
            Persist();
        }
    }

    public string SmtpPassword
    {
        get => _smtpPassword;
        set
        {
            this.RaiseAndSetIfChanged(ref _smtpPassword, value);
            Persist();
        }
    }

    public string SmtpFromName
    {
        get => _smtpFromName;
        set
        {
            this.RaiseAndSetIfChanged(ref _smtpFromName, value);
            Persist();
        }
    }

    public string SmtpFromAddress
    {
        get => _smtpFromAddress;
        set
        {
            this.RaiseAndSetIfChanged(ref _smtpFromAddress, value);
            Persist();
        }
    }

    public string SmtpStatus
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool SmtpStatusIsError
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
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

    public ReactiveCommand<Unit, Unit> TestSmtpCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleSmtpPasswordVisibilityCommand { get; }

    public SettingsSectionCategory Category => SettingsSectionCategory.Notifications;

    public void Initialise()
    {
        IsSmtpPasswordVisible = false;
    }

    private void ToggleSmtpPasswordVisibility()
    {
        IsSmtpPasswordVisible = !IsSmtpPasswordVisible;
    }

    private void Persist()
    {
        _messageBus.Publish(new SmtpSettingsChangedEvent(
            _smtpEnabled, _smtpHost, _smtpPort, _smtpUsername, _smtpPassword, _smtpFromName, _smtpFromAddress));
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
            SmtpStatus = $"The test email was not sent. {FriendlyError.Describe(ex)}";
            Log.Logger.Error(ex, "Sending the SMTP test email failed");
            SmtpStatusIsError = true;
        }
    }
}