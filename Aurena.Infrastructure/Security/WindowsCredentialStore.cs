// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Aurena.Core.Security;
using Aurena.Infrastructure.Security.Native;

namespace Aurena.Infrastructure.Security;

// ISecretStore over Windows Credential Manager, talked to directly through advapi32 rather than through
// Git Credential Manager. Two reasons GCM cannot serve this platform:
//
//   1. It builds a CommandContext before it binds any store, and that ctor hard-requires a `git` on the
//      path — which it then never runs. A Windows box without git therefore had no credential store at
//      all, whatever backing store it could otherwise have used.
//   2. Its Windows store derives the target name with `new Uri(service, UriKind.Absolute)`. GCM's service
//      is a git remote, so that is correct there; Aurena's keys are bare dotted strings, so every call
//      threw UriFormatException before it reached the OS — including the probe that decides whether a
//      store is usable. Windows fell back to in-memory secrets on every run, git installed or not.
//
// Talking to advapi32 ourselves settles both: no git, and the key is the key. See SecretStoreNaming.
[SupportedOSPlatform("windows")]
internal sealed class WindowsCredentialStore : ISecretStore
{
    public string? Get(string key)
    {
        if (!Advapi32.CredRead(SecretStoreNaming.TargetFor(key), CredentialType.Generic, 0, out var credential))
        {
            ThrowUnlessMissing(key, "read");
            return null;
        }

        try
        {
            var stored = Marshal.PtrToStructure<Win32Credential>(credential);
            if (stored.CredentialBlobSize <= 0 || stored.CredentialBlob == IntPtr.Zero)
            {
                return null;
            }

            var blob = new byte[stored.CredentialBlobSize];
            Marshal.Copy(stored.CredentialBlob, blob, 0, blob.Length);
            return Encoding.Unicode.GetString(blob);
        }
        finally
        {
            // CredRead allocates the whole structure — including the strings it points at — in one block
            // that only CredFree can release, so this must run even if unmarshalling throws.
            Advapi32.CredFree(credential);
        }
    }

    public void Set(string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            Delete(key);
            return;
        }

        // The store holds an opaque blob; UTF-16 is what Windows Credential Manager and every other
        // reader of a Generic credential (cmdkey, GCM itself) assume it to be.
        //
        // Note the size limit below now bounds *all* of Aurena's secrets together, not one of them:
        // BlobSecretStore hands this store a single entry holding the whole map. 2560 bytes is ~1280
        // characters of JSON, which is roomy for a handful of passwords and an API key or two, but it is
        // a real ceiling where per-key entries had none — hence the explicit failure rather than a
        // truncated write.
        var blob = Encoding.Unicode.GetBytes(value);
        if (blob.Length > Advapi32.MaxCredentialBlobBytes)
        {
            throw new ArgumentException(
                $"The secret for '{key}' is {blob.Length} bytes, over Windows Credential Manager's "
                + $"{Advapi32.MaxCredentialBlobBytes}-byte limit.",
                nameof(value));
        }

        var blobHandle = Marshal.AllocHGlobal(blob.Length);
        try
        {
            Marshal.Copy(blob, 0, blobHandle, blob.Length);

            var credential = new Win32Credential
            {
                Type = CredentialType.Generic,
                TargetName = SecretStoreNaming.TargetFor(key),
                CredentialBlobSize = blob.Length,
                CredentialBlob = blobHandle,
                Persist = CredentialPersist.LocalMachine,
                UserName = SecretStoreNaming.Account
            };

            if (!Advapi32.CredWrite(ref credential, 0))
            {
                throw new Win32Exception(
                    Marshal.GetLastPInvokeError(), $"Couldn't write the secret for '{key}' to Windows Credential Manager.");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(blobHandle);
        }
    }

    public void Delete(string key)
    {
        if (!Advapi32.CredDelete(SecretStoreNaming.TargetFor(key), CredentialType.Generic, 0))
        {
            ThrowUnlessMissing(key, "delete");
        }
    }

    /// <summary>
    ///     Turns the last P/Invoke failure into an exception, unless it was "no such credential" — which is
    ///     an ordinary answer for both a read and a delete, not a fault.
    /// </summary>
    private static void ThrowUnlessMissing(string key, string operation)
    {
        var error = Marshal.GetLastPInvokeError();
        if (error != Advapi32.ErrorNotFound)
        {
            throw new Win32Exception(
                error, $"Couldn't {operation} the secret for '{key}' in Windows Credential Manager.");
        }
    }
}