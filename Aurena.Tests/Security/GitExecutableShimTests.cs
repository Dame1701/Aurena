// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Security;

namespace Aurena.Tests.Security;

/// <summary>
///     Git Credential Manager builds a CommandContext before it binds any credential store, and that ctor
///     needs a <c>git</c> on the path — it never runs it, only resolves it. macOS may ship none, no Linux
///     distro is obliged to, and a Flatpak sandbox certainly does not, so without a stand-in every one of
///     those machines loses its OS keyring (and, before the fallback landed, refused to start at all).
///     These pin when the bundled stand-in is used and — just as important — when it stays out of the way.
/// </summary>
public sealed class GitExecutableShimTests
{
    private const string ShimDirectory = "/opt/aurena/git-shim";

    // The regression: no git anywhere, so GCM is pointed at the git we ship rather than left to throw.
    [Fact]
    public void Points_the_credential_manager_at_the_bundled_git_when_none_is_installed()
        => Assert.Equal(
            ShimDirectory,
            GitExecutableShim.Choose(
                isWindows: false, configuredExecPath: null, gitOnPath: false, ShimDirectory, shimPresent: true));

    // A real git wins: it is the one the user's own tooling uses, and GCM reads its configuration.
    [Fact]
    public void Stands_aside_for_an_installed_git()
        => Assert.Null(GitExecutableShim.Choose(
            isWindows: false, configuredExecPath: null, gitOnPath: true, ShimDirectory, shimPresent: true));

    // The self-healing case, stated as a property: whatever we did on a git-less run, the run after the
    // user installs git must behave as though we had never been involved. Nothing we set persists beyond
    // the process, so this is the whole of it.
    [Fact]
    public void Steps_back_out_once_git_is_installed_later()
    {
        Assert.NotNull(GitExecutableShim.Choose(
            isWindows: false, configuredExecPath: null, gitOnPath: false, ShimDirectory, shimPresent: true));

        Assert.Null(GitExecutableShim.Choose(
            isWindows: false, configuredExecPath: null, gitOnPath: true, ShimDirectory, shimPresent: true));
    }

    // GIT_EXEC_PATH set by the user is a deliberate choice about their git — never ours to overwrite.
    [Theory]
    [InlineData("/usr/lib/git-core")]
    [InlineData("/opt/homebrew/bin")]
    public void Leaves_an_explicit_git_exec_path_alone(string configured)
        => Assert.Null(GitExecutableShim.Choose(
            isWindows: false, configured, gitOnPath: false, ShimDirectory, shimPresent: true));

    // Windows ships no git and GCM appends '.exe' to GIT_EXEC_PATH, so a shell-script stand-in can never
    // satisfy it there. Declining keeps the in-memory fallback as the honest Windows answer.
    [Fact]
    public void Declines_on_windows_where_a_script_cannot_stand_in()
        => Assert.Null(GitExecutableShim.Choose(
            isWindows: true, configuredExecPath: null, gitOnPath: false, ShimDirectory, shimPresent: true));

    // Pointing GCM at a directory with no git in it would trade one failure for a more confusing one.
    [Fact]
    public void Declines_when_the_bundled_git_is_missing_from_the_payload()
        => Assert.Null(GitExecutableShim.Choose(
            isWindows: false, configuredExecPath: null, gitOnPath: false, ShimDirectory, shimPresent: false));

    [Fact]
    public void Finds_git_on_a_path_that_holds_it()
        => Assert.True(GitExecutableShim.IsOnPath(
            "git",
            string.Join(Path.PathSeparator, "/nowhere", "/usr/bin"),
            candidate => candidate == Path.Combine("/usr/bin", "git")));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("/nowhere")]
    public void Reports_no_git_when_the_path_does_not_hold_one(string? path)
        => Assert.False(GitExecutableShim.IsOnPath("git", path, _ => false));
}
