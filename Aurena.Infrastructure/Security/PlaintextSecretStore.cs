// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.Versioning;
using Aurena.Core;
using Aurena.Core.Security;

namespace Aurena.Infrastructure.Security;

// The Linux last resort: one file per secret under AurenaPaths.SecretsDirectory, used only when the
// session has no keyring behind org.freedesktop.secrets — a headless box, a container, a Flatpak with no
// portal. Linux is the only platform that needs this; Windows and macOS always have an OS store.
//
// The contents are NOT encrypted. That is worth having over losing the secret on every restart, but only
// as a fallback the user is told about (see the warning where this is selected), never as a first choice.
// Directory and files are owner-only, which is the whole of the protection.
[SupportedOSPlatform("linux")]
internal sealed class PlaintextSecretStore : ISecretStore
{
    private const UnixFileMode OwnerOnlyDirectory =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private const UnixFileMode OwnerOnlyFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private readonly string _directory;

    /// <summary>
    ///     Takes the directory it writes to so the store can be tested against a temporary one — these are
    ///     real files, and a test has no business writing into the user's own secrets folder.
    /// </summary>
    internal PlaintextSecretStore(string? directory = null)
    {
        _directory = directory ?? AurenaPaths.SecretsDirectory;
    }

    public string? Get(string key)
    {
        var path = PathFor(key);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    public void Set(string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            Delete(key);
            return;
        }

        Directory.CreateDirectory(_directory, OwnerOnlyDirectory);

        var path = PathFor(key);

        // Create the file owner-only *before* anything is written to it: writing first and tightening
        // afterwards leaves the secret world-readable for the width of that gap.
        using (var handle = File.Open(path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            File.SetUnixFileMode(handle.SafeFileHandle, OwnerOnlyFile);
        }

        File.WriteAllText(path, value);
    }

    public void Delete(string key)
    {
        // File.Delete tolerates a missing file but not a missing directory, and the directory is only
        // created on first write — so a delete before anything was ever stored has to be checked, not
        // assumed. Blanking a settings field on a fresh install takes exactly that path.
        var path = PathFor(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     The file a key is stored in. The key is escaped rather than used raw: every key the app ships is
    ///     already a safe dotted string, but a key is an ordinary string by contract and one containing a
    ///     separator would otherwise write outside the secrets directory.
    /// </summary>
    private string PathFor(string key)
        => Path.Combine(_directory, Uri.EscapeDataString(key) + ".secret");
}