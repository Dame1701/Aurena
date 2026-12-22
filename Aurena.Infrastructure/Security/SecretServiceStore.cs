// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Aurena.Core.Security;
using Aurena.Infrastructure.Security.Native;

namespace Aurena.Infrastructure.Security;

// ISecretStore over the freedesktop Secret Service (gnome-keyring, ksecretd, KWallet's compat bridge),
// reached through libsecret directly rather than through Git Credential Manager — so Linux needs no `git`
// on the path to have a keyring, and the same naming policy serves every platform.
//
// Items are filed under the schema and attributes GCM used, so a machine upgrading from a GCM-backed
// build finds the secrets it already had. See Libsecret.SchemaName.
[SupportedOSPlatform("linux")]
internal sealed class SecretServiceStore : ISecretStore
{
    public string? Get(string key)
    {
        using var attributes = SecretAttributes.For(key);
        var schema = Libsecret.CreateSchema();

        var secret = Libsecret.secret_password_lookupv_sync(ref schema, attributes.Handle, IntPtr.Zero, out var error);
        ThrowIfError(error, key, "look up");

        if (secret == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUTF8(secret);
        }
        finally
        {
            // Not g_free: this one wipes the plaintext before releasing the page.
            Libsecret.secret_password_free(secret);
        }
    }

    public void Set(string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            Delete(key);
            return;
        }

        using var attributes = SecretAttributes.For(key);
        var schema = Libsecret.CreateSchema();
        var target = SecretStoreNaming.TargetFor(key);

        // A null collection means the user's default keyring. The label is what a keyring browser
        // (Seahorse, KWalletManager) shows, so it gets the same target name the secret is filed under.
        var stored = Libsecret.secret_password_storev_sync(
            ref schema, attributes.Handle, null, target, value, IntPtr.Zero, out var error);

        ThrowIfError(error, key, "store");

        if (stored == 0)
        {
            throw new InvalidOperationException(
                $"The Secret Service refused to store the secret for '{key}' without reporting why.");
        }
    }

    public void Delete(string key)
    {
        using var attributes = SecretAttributes.For(key);
        var schema = Libsecret.CreateSchema();

        // A false return means "no such item", which is an ordinary answer for a delete, so only a
        // populated GError is a failure worth raising.
        Libsecret.secret_password_clearv_sync(ref schema, attributes.Handle, IntPtr.Zero, out var error);
        ThrowIfError(error, key, "delete");
    }

    /// <summary>
    ///     Raises the GError libsecret reported, if any, and releases it.
    /// </summary>
    private static void ThrowIfError(IntPtr error, string key, string operation)
    {
        if (error == IntPtr.Zero)
        {
            return;
        }

        var detail = Marshal.PtrToStructure<GError>(error);
        var message = detail.Message == IntPtr.Zero ? "no detail" : Marshal.PtrToStringUTF8(detail.Message);
        Libsecret.g_error_free(error);

        throw new InvalidOperationException(
            $"Couldn't {operation} the secret for '{key}' in the Secret Service: {message} (code {detail.Code}).");
    }

    /// <summary>
    ///     The GHashTable of lookup attributes identifying one secret, and the unmanaged strings inside it.
    ///     libsecret matches on these rather than on the schema name, so they <em>are</em> the address of
    ///     the secret — see <see cref="SecretStoreNaming" />.
    /// </summary>
    private readonly struct SecretAttributes : IDisposable
    {
        // glib's string hash/equal functions, by address — g_hash_table_new takes them as callbacks, so
        // they are exports rather than anything the P/Invoke marshaller can name. Resolved once: the
        // library handle is process-lifetime, and reloading it per lookup would leak a reference a call.
        private static readonly IntPtr StringHash;
        private static readonly IntPtr StringEqual;

        static SecretAttributes()
        {
            var glib = NativeLibrary.Load("libglib-2.0.so.0");
            StringHash = NativeLibrary.GetExport(glib, "g_str_hash");
            StringEqual = NativeLibrary.GetExport(glib, "g_str_equal");
        }

        private readonly IntPtr _keys;
        private readonly IntPtr _values;
        private readonly IntPtr _accountKey;
        private readonly IntPtr _accountValue;

        internal IntPtr Handle { get; }

        private SecretAttributes(IntPtr handle, IntPtr keys, IntPtr values, IntPtr accountKey, IntPtr accountValue)
        {
            Handle = handle;
            _keys = keys;
            _values = values;
            _accountKey = accountKey;
            _accountValue = accountValue;
        }

        internal static SecretAttributes For(string key)
        {
            var table = Libsecret.g_hash_table_new(StringHash, StringEqual);

            var serviceKey = Marshal.StringToCoTaskMemUTF8(Libsecret.ServiceAttribute);
            var serviceValue = Marshal.StringToCoTaskMemUTF8(SecretStoreNaming.TargetFor(key));
            var accountKey = Marshal.StringToCoTaskMemUTF8(Libsecret.AccountAttribute);
            var accountValue = Marshal.StringToCoTaskMemUTF8(SecretStoreNaming.Account);

            Libsecret.g_hash_table_insert(table, serviceKey, serviceValue);
            Libsecret.g_hash_table_insert(table, accountKey, accountValue);

            return new SecretAttributes(table, serviceKey, serviceValue, accountKey, accountValue);
        }

        public void Dispose()
        {
            Libsecret.g_hash_table_destroy(Handle);
            Marshal.FreeCoTaskMem(_keys);
            Marshal.FreeCoTaskMem(_values);
            Marshal.FreeCoTaskMem(_accountKey);
            Marshal.FreeCoTaskMem(_accountValue);
        }
    }
}