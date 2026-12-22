// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace Aurena.Infrastructure.Services;

public sealed class SmtpEmailService : IEmailService
{
    private readonly ILogger<SmtpEmailService> _logger;
    private readonly SmtpSettings _settings;

    public SmtpEmailService(SmtpSettings settings, IMemoryMessageBus messageBus, ILogger<SmtpEmailService> logger)
    {
        _settings = settings;
        _logger = logger;
        messageBus.Subscribe<SmtpSettingsChangedEvent>(OnSettingsChanged);
    }

    public bool IsConfigured =>
        _settings.Enabled &&
        !string.IsNullOrWhiteSpace(_settings.Host) &&
        !string.IsNullOrWhiteSpace(_settings.Username) &&
        !string.IsNullOrWhiteSpace(_settings.Password) &&
        !string.IsNullOrWhiteSpace(_settings.FromAddress);

    public async Task<bool> SendAsync(
        string to,
        string subject,
        string body,
        string? attachmentPath = null,
        CancellationToken ct = default)
    {
        if (!IsConfigured)
        {
            return false;
        }

        using var client = new SmtpClient();
        await client.ConnectAsync(_settings.Host, _settings.Port, SecureSocketOptions.StartTls, ct);
        await client.AuthenticateAsync(_settings.Username, _settings.Password, ct);

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_settings.FromName, _settings.FromAddress));
        message.To.Add(new MailboxAddress(string.Empty, to));
        message.Subject = subject;

        var builder = new BodyBuilder
        {
            TextBody = body
        };
        if (attachmentPath is not null && File.Exists(attachmentPath))
        {
            await builder.Attachments.AddAsync(attachmentPath, ct);
        }

        message.Body = builder.ToMessageBody();

        await client.SendAsync(message, ct);
        await client.DisconnectAsync(true, ct);

        _logger.LogInformation("Email sent to {To}: {Subject}", to, subject);
        return true;
    }

    private void OnSettingsChanged(SmtpSettingsChangedEvent e)
    {
        _settings.Enabled = e.Enabled;
        _settings.Host = e.Host;
        _settings.Port = e.Port;
        _settings.Username = e.Username;
        _settings.Password = e.Password;
        _settings.FromName = e.FromName;
        _settings.FromAddress = e.FromAddress;
    }
}