// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Aurena.Core.Security;
using Aurena.Infrastructure.Security.Native;

namespace Aurena.Infrastructure.Security;

// ISecretStore over the macOS login Keychain, reached through Security.framework directly rather than
// through Git Credential Manager — so macOS, like Windows and Linux, needs no `git` on the path to have a
// credential store, and one naming policy serves all three (see SecretStoreNaming).
//
// A note for anyone debugging a prompt rather than a failure: the keychain grants silent access per
// binary, keyed on its code signature. An ad-hoc signature is not a stable identity across rebuilds, so
// every fresh build can re-prompt until the app is signed with a Developer ID. That is the keychain
// working as designed, not this store misbehaving — see docs/multi-platform-bundling.md.
[SupportedOSPlatform("macos")]
internal sealed class MacKeychainStore : ISecretStore
{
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
                    SecurityFramework.CFRelease(created);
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
