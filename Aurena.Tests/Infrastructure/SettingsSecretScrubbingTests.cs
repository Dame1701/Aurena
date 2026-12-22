// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Nodes;
using Aurena.Core.Events;
using Aurena.Infrastructure.Services;
using Aurena.Testing;

namespace Aurena.Tests.Infrastructure;

// Credentials moved into the OS credential store in August 2026; builds before that wrote them as
// plaintext straight into appsettings.json. Hydration still falls back to the JSON value, so an upgrade
// keeps working — but the save that migrates a secret into the store has to take the plaintext copy with
// it, or the file keeps a readable password for good and the move buys the user nothing.
//
// Declining to write the key does not achieve that: SettingsPersistenceService loads the section and
// mutates it in place (see UpdateSettingAsync), so anything already on disk that the mapping doesn't
// touch is preserved. Only an explicit removal clears it.
//
// The Subsonic and Podcast sections are covered by their own plugins' tests; this is the host-owned SMTP
// section, whose mapping is registered by the service itself rather than contributed.
public class SettingsSecretScrubbingTests
{
    private static readonly SmtpSettingsChangedEvent SampleEvent =
        new(true, "smtp.example.com", 587, "someone", "new-password", "Aurena", "aurena@example.com");

    private static SettingsPersistenceProbe Probe()
    {
        var probe = new SettingsPersistenceProbe();
        SettingsPersistenceService.RegisterBuiltInMappings(probe);
        return probe;
    }

    [Fact]
    public void Smtp_save_removes_a_plaintext_password_left_by_an_older_build()
    {
        var existing = new JsonObject
        {
            ["Host"] = "smtp.example.com",
            ["Username"] = "someone",
            ["Password"] = "plaintext-from-an-older-build"
        };

        var (section, json) = Probe().Apply(SampleEvent, existing);

        Assert.Equal("Smtp", section);
        Assert.False(json.ContainsKey("Password"));

        // The rest of the section still round-trips, so this is a scrub and not a section reset.
        Assert.Equal("smtp.example.com", (string)json["Host"]!);
        Assert.Equal("someone", (string)json["Username"]!);
    }

    // A section that never held a plaintext password must end up just as clean — the removal is
    // unconditional, so this pins that it neither resurrects the key nor fails on an absent one.
    [Fact]
    public void Smtp_save_writes_no_password_when_none_was_stored()
    {
        var (_, json) = Probe().Apply(SampleEvent);

        Assert.False(json.ContainsKey("Password"));
        Assert.Equal(587, (int)json["Port"]!);
    }
}
