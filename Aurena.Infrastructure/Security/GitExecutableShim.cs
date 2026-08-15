// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Security;

// Git Credential Manager builds a CommandContext before it binds ANY credential store, and that ctor
// fails outright without a `git` on the path — so a machine with no git has no OS keyring, whatever
// backing store it could otherwise have used. It only *resolves* git though; nothing in Aurena's use of
// GCM ever executes it (verified by tracing: zero invocations, with and without GCM_CREDENTIAL_STORE
// set). So the fix is a git that exists and reports nothing, shipped in the payload — see git-shim/git.
//
// This never touches the machine: no PATH entry, no installed file, just GIT_EXEC_PATH set for this
// process. An installed git always wins, so the run after a user installs one behaves as if we had never
// been here — nothing to migrate, because where secrets live was never a function of the git binary.
internal static class GitExecutableShim
{
    // GCM reads this itself: it looks for '<GIT_EXEC_PATH>/git' before searching PATH, so setting it is
    // how we hand it the git we ship without putting anything on the user's PATH.
    internal const string ExecPathVariable = "GIT_EXEC_PATH";

    private const string GitProgram = "git";

    // The payload subfolder holding the stand-in, so it is never mistaken for — or able to shadow — a real
    // git: it sits one level below the app's own directory, which is not on anyone's PATH.
    private const string ShimDirectoryName = "git-shim";

    /// <summary>
    ///     Points GCM at the bundled git when the machine has none, so it can reach the OS keyring.
    /// </summary>
    internal static void Ensure(ILogger logger)
    {
        var shimDirectory = Path.Combine(AppContext.BaseDirectory, ShimDirectoryName);
        var chosen = Choose(
            OperatingSystem.IsWindows(),
            Environment.GetEnvironmentVariable(ExecPathVariable),
            IsOnPath(GitProgram, Environment.GetEnvironmentVariable("PATH"), File.Exists),
            shimDirectory,
            shimPresent: File.Exists(Path.Combine(shimDirectory, GitProgram)));

        if (chosen is null)
        {
            return;
        }

        Environment.SetEnvironmentVariable(ExecPathVariable, chosen);
        logger.LogInformation(
            "No git is installed, so the credential manager is pointed at the bundled stand-in in {Directory} "
            + "to keep the OS keyring available.",
            chosen);
    }

    /// <summary>
    ///     The directory to hand GCM as <c>GIT_EXEC_PATH</c>, or <c>null</c> to leave it alone. Split from
    ///     the environment it reads so the policy can be tested without one.
    /// </summary>
    internal static string? Choose(
        bool isWindows, string? configuredExecPath, bool gitOnPath, string shimDirectory, bool shimPresent)
    {
        // A real git wins — it is what the user's own tooling uses and what GCM reads configuration from.
        // An explicit GIT_EXEC_PATH is a deliberate choice about that git, so it is not ours to overwrite.
        if (gitOnPath || !string.IsNullOrWhiteSpace(configuredExecPath))
        {
            return null;
        }

        // Windows resolves GIT_EXEC_PATH as '<dir>/git.exe', so a shell script can never stand in there;
        // those machines fall back to in-memory secrets rather than to something that half-works.
        // Pointing at a directory with no git in it would likewise trade one failure for a stranger one.
        return isWindows || !shimPresent ? null : shimDirectory;
    }

    /// <summary>
    ///     Whether <paramref name="program" /> sits in any directory of <paramref name="path" />. Takes the
    ///     existence check so the search can be tested without a filesystem.
    /// </summary>
    internal static bool IsOnPath(string program, string? path, Func<string, bool> exists)
        => path?
            .Split(Path.PathSeparator)
            .Any(directory => !string.IsNullOrWhiteSpace(directory) && exists(Path.Combine(directory, program)))
        ?? false;
}
