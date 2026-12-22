// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Aurena.Core.Security;
using Aurena.Infrastructure.Security.Native;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Security;

// ISecretStore over the macOS login Keychain, reached through Security.framework directly rather than
// through Git Credential Manager — so macOS, like Windows and Linux, needs no `git` on the path to have a
// credential store, and one naming policy serves all three (see SecretStoreNaming).
//
// A note for anyone debugging a prompt rather than a failure: the keychain grants silent access per
// item, keyed on the accessing binary's code signature. An ad-hoc signature is not a stable identity
// across rebuilds, so the default access control asks again after every build — and asked once per secret
// besides, back when each secret was its own item. Two things settle that: BlobSecretStore leaves exactly
// one item to ask about, and items created here are given an access-control list that trusts any
// application, so there is nothing left to ask. That last part is a deliberate trade — it is the ACL
// `security add-generic-password -A` writes, and it is the protection Windows Credential Manager and the
// freedesktop Secret Service already offer, neither of which has a per-application ACL at all. Any process
// running as this user can read the item; the file permissions on the keychain remain the boundary.
[SupportedOSPlatform("macos")]
internal sealed class MacKeychainStore : ISecretStore
{
    private readonly ILogger _logger;

    internal MacKeychainStore(ILogger logger)
    {
        _logger = logger;
    }

    public string? Get(string key)
    {
        var target = SecretStoreNaming.TargetFor(key);
        var status = Find(target, out var length, out var data, out var item);

        try
        {
            if (status == SecurityFramework.ErrorSecItemNotFound)
            {
                return null;
            }

            ThrowIfFailed(status, key, "read");
            return data == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(data, (int)length);
        }
        finally
        {
            Release(data, item);
        }
    }

    public void Set(string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            Delete(key);
            return;
        }

        var target = SecretStoreNaming.TargetFor(key);
        var secret = Encoding.UTF8.GetBytes(value);
        var status = Find(target, out _, out var data, out var item);

        try
        {
            switch (status)
            {
                // An existing item is modified rather than replaced, so the access-control list the user
                // already granted survives — deleting and re-adding would prompt again.
                case SecurityFramework.OK:
                    ThrowIfFailed(
                        SecurityFramework.SecKeychainItemModifyAttributesAndData(
                            item, IntPtr.Zero, (uint)secret.Length, secret),
                        key,
                        "update");
                    return;

                case SecurityFramework.ErrorSecItemNotFound:
                    ThrowIfFailed(
                        SecurityFramework.SecKeychainAddGenericPassword(
                            IntPtr.Zero,
                            ByteLength(target), target,
                            ByteLength(SecretStoreNaming.Account), SecretStoreNaming.Account,
                            (uint)secret.Length, secret,
                            out var created),
                        key,
                        "store");

                    try
                    {
                        TrustEveryApplication(created, target);
                    }
                    finally
                    {
                        SecurityFramework.CFRelease(created);
                    }

                    return;

                default:
                    ThrowIfFailed(status, key, "store");
                    return;
            }
        }
        finally
        {
            Release(data, item);
        }
    }

    public void Delete(string key)
    {
        var status = Find(SecretStoreNaming.TargetFor(key), out _, out var data, out var item);

        try
        {
            if (status == SecurityFramework.ErrorSecItemNotFound)
            {
                return;
            }

            ThrowIfFailed(status, key, "delete");
            ThrowIfFailed(SecurityFramework.SecKeychainItemDelete(item), key, "delete");
        }
        finally
        {
            Release(data, item);
        }
    }

    /// <summary>
    ///     Replaces a new item's default access-control list — which trusts only the exact binary that
    ///     created it — with one that trusts any application, so no later build is ever prompted for.
    /// </summary>
    /// <remarks>
    ///     Failing here costs a prompt, not the secret, so it is logged rather than thrown: refusing to
    ///     save a password the user just typed because its ACL could not be relaxed would be the worse
    ///     outcome of the two.
    /// </remarks>
    private void TrustEveryApplication(IntPtr item, string target)
    {
        var descriptor = IntPtr.Zero;
        var access = IntPtr.Zero;
        var acls = IntPtr.Zero;

        try
        {
            descriptor = SecurityFramework.CFStringCreateWithCString(
                IntPtr.Zero, Encoding.UTF8.GetBytes(target + "\0"), SecurityFramework.CFStringEncodingUtf8);

            var status = SecurityFramework.SecAccessCreate(descriptor, IntPtr.Zero, out access);
            if (status != SecurityFramework.OK
                || (status = SecurityFramework.SecAccessCopyACLList(access, out acls)) != SecurityFramework.OK)
            {
                Warn(status);
                return;
            }

            // Every entry, not just the one authorising a read: an item whose data any application may
            // decrypt but whose ACL only this build may change would still prompt on the next write.
            var count = SecurityFramework.CFArrayGetCount(acls);
            for (nint i = 0; i < count; i++)
            {
                status = SecurityFramework.SecACLSetContents(
                    SecurityFramework.CFArrayGetValueAtIndex(acls, i),
                    IntPtr.Zero,
                    descriptor,
                    SecurityFramework.NoKeychainPrompt);

                if (status != SecurityFramework.OK)
                {
                    Warn(status);
                    return;
                }
            }

            status = SecurityFramework.SecKeychainItemSetAccess(item, access);
            if (status != SecurityFramework.OK)
            {
                Warn(status);
            }
        }
        finally
        {
            ReleaseIfSet(acls);
            ReleaseIfSet(access);
            ReleaseIfSet(descriptor);
        }

        void Warn(int status)
        {
            _logger.LogWarning(
                "Couldn't grant every application access to the keychain item (status {Status}), so macOS will "
                + "ask for permission the first time each build reads it.",
                status);
        }
    }

    private static void ReleaseIfSet(IntPtr reference)
    {
        if (reference != IntPtr.Zero)
        {
            SecurityFramework.CFRelease(reference);
        }
    }

    private static int Find(string target, out uint length, out IntPtr data, out IntPtr item)
        => SecurityFramework.SecKeychainFindGenericPassword(
            IntPtr.Zero,
            ByteLength(target), target,
            ByteLength(SecretStoreNaming.Account), SecretStoreNaming.Account,
            out length, out data, out item);

    /// <summary>
    ///     The length Security.framework expects for a string argument: the marshalled UTF-8 byte count,
    ///     not the character count. The two differ the moment a key stops being ASCII.
    /// </summary>
    private static uint ByteLength(string value) => (uint)Encoding.UTF8.GetByteCount(value);

    private static void Release(IntPtr data, IntPtr item)
    {
        if (data != IntPtr.Zero)
        {
            SecurityFramework.SecKeychainItemFreeContent(IntPtr.Zero, data);
        }

        if (item != IntPtr.Zero)
        {
            SecurityFramework.CFRelease(item);
        }
    }

    private static void ThrowIfFailed(int status, string key, string operation)
    {
        if (status == SecurityFramework.OK)
        {
            return;
        }

        var detail = status switch
        {
            SecurityFramework.ErrorSecInteractionNotAllowed =>
                " — the keychain is locked and this session cannot prompt to unlock it",
            SecurityFramework.ErrorSecAuthFailed =>
                " — the keychain refused access to this application",
            _ => string.Empty
        };

        throw new InvalidOperationException(
            $"Couldn't {operation} the secret for '{key}' in the macOS keychain (status {status}){detail}.");
    }
}