// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Security;

namespace Aurena.Tests.Security;

/// <summary>
///     Git Credential Manager picks a backing store for us on Windows and macOS but refuses to on Linux,
///     throwing "No credential store has been selected." on the first read — which happens while options
///     are being constructed, so the whole app dies at startup. These pin the policy that stands in for
///     GCM's missing Linux default.
/// </summary>
public sealed class LinuxCredentialStoreSelectorTests
{
    // The regression: on Linux with nothing configured, we must always hand GCM a store. Any null here
    // is the startup crash coming back.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void Always_chooses_a_store_on_linux_when_none_is_configured(bool graphical, bool libsecret)
        => Assert.NotNull(LinuxCredentialStoreSelector.Choose(true, null, graphical, libsecret));

    [Fact]
    public void Prefers_the_secret_service_when_the_desktop_can_back_it()
        => Assert.Equal(
            LinuxCredentialStoreSelector.SecretService,
            LinuxCredentialStoreSelector.Choose(true, null, graphicalSession: true, libsecretPresent: true));

    // A headless box (the Pi appliance) and a desktop with no libsecret both land on plaintext — the
    // deliberate trade: unencrypted at rest beats forgetting every password on restart.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void Falls_back_to_plaintext_without_a_usable_keyring(bool graphical, bool libsecret)
        => Assert.Equal(
            LinuxCredentialStoreSelector.Plaintext,
            LinuxCredentialStoreSelector.Choose(true, null, graphical, libsecret));

    // Off Linux GCM defaults correctly by itself; overriding would swap the Keychain / Credential
    // Manager for something worse.
    [Fact]
    public void Leaves_gcm_alone_off_linux()
        => Assert.Null(LinuxCredentialStoreSelector.Choose(false, null, graphicalSession: true, libsecretPresent: true));

    [Theory]
    [InlineData("gpg")]
    [InlineData("cache")]
    [InlineData("none")]
    public void Leaves_an_explicit_choice_alone(string configured)
        => Assert.Null(LinuxCredentialStoreSelector.Choose(true, configured, graphicalSession: true, libsecretPresent: true));

    // An empty-but-present variable is not a choice — treat it as unset rather than letting GCM throw.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Treats_a_blank_variable_as_unset(string configured)
        => Assert.NotNull(LinuxCredentialStoreSelector.Choose(true, configured, graphicalSession: true, libsecretPresent: true));
}
