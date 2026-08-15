// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Security;
using GitCredentialManager;
using Microsoft.Extensions.Logging.Abstractions;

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

    // GCM's PosixSessionManager.IsDesktopSession accepts DISPLAY *or* WAYLAND_DISPLAY, so a session with
    // Xwayland off (GNOME's Xwayland-less mode, a bare sway/Hyprland) has a working keyring and no
    // DISPLAY. Reading DISPLAY alone drops that desktop to unencrypted plaintext for nothing.
    [Theory]
    [InlineData(":0", null)]
    [InlineData(":0", "wayland-0")]
    [InlineData(null, "wayland-0")]
    public void Treats_either_display_variable_as_a_graphical_session(string? display, string? waylandDisplay)
        => Assert.True(LinuxCredentialStoreSelector.IsGraphicalSession(display, waylandDisplay));

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "   ")]
    public void Treats_a_session_with_neither_display_variable_as_headless(string? display, string? waylandDisplay)
        => Assert.False(LinuxCredentialStoreSelector.IsGraphicalSession(display, waylandDisplay));

    // The other door into the startup crash: GCM_CREDENTIAL_STORE is an *environment* variable, so it is
    // routinely inherited from a shell that set it for git — 'secretservice' on a box now reached over
    // SSH, 'gpg' with no initialised pass store. GCM validates it on first read, which happens while
    // settings hydrate during DI construction, and the app dies. Respect the choice, but verify it.
    [LinuxFact]
    public void Falls_back_to_plaintext_when_the_configured_store_cannot_be_used()
    {
        var previous = Environment.GetEnvironmentVariable(LinuxCredentialStoreSelector.StoreVariable);
        try
        {
            Environment.SetEnvironmentVariable(LinuxCredentialStoreSelector.StoreVariable, "gpg");

            var store = LinuxCredentialStoreSelector.Create("aurena-test", NullLogger.Instance, CreateStore);

            Assert.IsType<WorkingStore>(store);
            Assert.Equal(
                LinuxCredentialStoreSelector.Plaintext,
                Environment.GetEnvironmentVariable(LinuxCredentialStoreSelector.StoreVariable));
        }
        finally
        {
            Environment.SetEnvironmentVariable(LinuxCredentialStoreSelector.StoreVariable, previous);
        }
    }

    // The third door into the startup crash, and the one the Flatpak walked through: GCM builds a
    // CommandContext before it binds any store, and that ctor hard-requires a `git` on the path ("Failed
    // to locate 'git' executable on the path."). A sandbox — or any Linux box without git installed — has
    // none, so the *factory itself* throws and no choice of store can save it. Selecting a store is this
    // class's job; surviving a GCM that cannot be built at all is the same job, because the caller is a
    // DI factory and an exception there is a dead app.
    [Fact]
    public void Reports_no_store_when_the_credential_manager_cannot_be_constructed()
    {
        var previous = Environment.GetEnvironmentVariable(LinuxCredentialStoreSelector.StoreVariable);
        try
        {
            Environment.SetEnvironmentVariable(LinuxCredentialStoreSelector.StoreVariable, null);

            Assert.Null(LinuxCredentialStoreSelector.Create("aurena-test", NullLogger.Instance, NoGit));
        }
        finally
        {
            Environment.SetEnvironmentVariable(LinuxCredentialStoreSelector.StoreVariable, previous);
        }
    }

    // Stands in for GCM on a machine with no git: the store is never reached because the context in front
    // of it cannot be built.
    private static ICredentialStore NoGit(string storeNamespace)
        => throw new("Failed to locate 'git' executable on the path.");

    // Stands in for GCM, which reads the same variable to decide what it binds: every store but plaintext
    // is unreachable in this session, and — as GCM does — it only says so on the first read.
    private static ICredentialStore CreateStore(string storeNamespace)
        => Environment.GetEnvironmentVariable(LinuxCredentialStoreSelector.StoreVariable) == LinuxCredentialStoreSelector.Plaintext
            ? new WorkingStore()
            : new UnusableStore();

    private sealed class WorkingStore : ICredentialStore
    {
        public IList<string> GetAccounts(string service) => [];

        public ICredential? Get(string service, string account) => null;

        public void AddOrUpdate(string service, string account, string secret)
        {
        }

        public bool Remove(string service, string account) => false;
    }

    private sealed class UnusableStore : ICredentialStore
    {
        public IList<string> GetAccounts(string service) => throw Unusable();

        public ICredential Get(string service, string account) => throw Unusable();

        public void AddOrUpdate(string service, string account, string secret) => throw Unusable();

        public bool Remove(string service, string account) => throw Unusable();

        private static Exception Unusable() => new("Password store has not been initialized.");
    }
}

/// <summary>
///     A <see cref="FactAttribute" /> that reports the test as <em>skipped</em> off Linux — for tests of the
///     store selection that only happens on Linux. Skipping rather than returning early follows
///     <c>UnprivilegedPosixFactAttribute</c>: a test that could not run must never count as one that passed.
/// </summary>
public sealed class LinuxFactAttribute : FactAttribute
{
    public LinuxFactAttribute()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip = "Linux-only credential store selection";
        }
    }
}
