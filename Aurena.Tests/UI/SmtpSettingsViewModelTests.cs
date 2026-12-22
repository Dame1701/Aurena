// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.Services;
using Aurena.UI.Editors;

namespace Aurena.Tests.UI;

// The SMTP section auto-saves: every edited field persists on change, with no Save button to press.
// Verification (the Test button) stays a separate, explicit action.
public sealed class SmtpSettingsViewModelTests
{
    private readonly SyncBus _bus = new();

    private SmtpSettingsViewModel CreateViewModel(SmtpSettings? settings = null)
        => new(_bus, settings ?? new SmtpSettings(), new FakeEmailService());

    [Fact]
    public void EditingAField_PersistsImmediately()
    {
        var vm = CreateViewModel();

        vm.SmtpHost = "smtp.example.com";

        var published = _bus.Published.OfType<SmtpSettingsChangedEvent>().Last();
        Assert.Equal("smtp.example.com", published.Host);
    }

    [Fact]
    public void EditingEveryField_CarriesTheWholeSectionEachTime()
    {
        var vm = CreateViewModel();

        vm.SmtpHost = "smtp.example.com";
        vm.SmtpPort = 2525;
        vm.SmtpUsername = "me@example.com";
        vm.SmtpFromAddress = "from@example.com";

        var published = _bus.Published.OfType<SmtpSettingsChangedEvent>().Last();
        Assert.Equal("smtp.example.com", published.Host);
        Assert.Equal(2525, published.Port);
        Assert.Equal("me@example.com", published.Username);
        Assert.Equal("from@example.com", published.FromAddress);
    }

    [Fact]
    public void TurningTheFeatureOff_PersistsTheDisabledState()
    {
        var vm = CreateViewModel(new SmtpSettings
        {
            Enabled = true,
            Host = "smtp.example.com"
        });

        vm.SmtpEnabled = false;

        var published = _bus.Published.OfType<SmtpSettingsChangedEvent>().Last();
        Assert.False(published.Enabled);
    }

    [Fact]
    public void Construction_DoesNotPersist()
    {
        _ = CreateViewModel(new SmtpSettings
        {
            Host = "smtp.example.com"
        });

        Assert.Empty(_bus.Published);
    }

    private sealed class FakeEmailService : IEmailService
    {
        public bool IsConfigured => true;

        public Task<bool> SendAsync(string to, string subject, string body, string? attachmentPath = null,
            CancellationToken ct = default)
            => Task.FromResult(true);
    }
}