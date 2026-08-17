// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
// The SecretSchema layout below is derived from Git Credential Manager
// (src/shared/Core/Interop/Linux/Native/Libsecret.cs) — Copyright (c) GitHub, Inc. and contributors,
// MIT License. See docs/THIRD-PARTY-LICENSES.md for the notice.
//
// The entry points are not GCM's. GCM drives the low-level secret_service_* API because it enumerates
// and unlocks collections; ISecretStore addresses one secret at a time, so this uses libsecret's simple
// password API instead — a third of the interop and no manual GList/SecretItem lifetimes.
using System.Runtime.InteropServices;

namespace Aurena.Infrastructure.Security.Native;

// https://gnome.pages.gitlab.gnome.org/libsecret/
internal static class Libsecret
{
    private const string LibraryName = "libsecret-1.so.0";
    private const string GLibLibraryName = "libglib-2.0.so.0";

    // The schema every Aurena secret is filed under, recorded on each item as its 'xdg:schema' attribute
    // and shown by keyring browsers. Our own app id, not the "com.microsoft.GitCredentialManager" the
    // GCM-backed builds wrote: this deliberately does NOT read secrets those builds stored.
    //
    // Compatibility was possible but not worth its price. GCM writes the secret with the content type
    // "plain/text" — a transposition of "text/plain" — and reads it back as raw bytes, so it never
    // notices. libsecret's simple password API returns values through secret_value_get_text(), which
    // yields nothing for any other content type, so reading GCM's items would have meant dropping to the
    // low-level secret_service_* API: GList and SecretItem lifetimes, unsafe pointers, three times the
    // interop — all to stay bug-compatible with a typo. Since 1.1.0 is unreleased there is nothing in the
    // field to preserve, so we store a correct text/plain value under our own schema instead.
    internal const string SchemaName = "io.github.damiencgreen.Aurena";

    internal const string ServiceAttribute = "service";
    internal const string AccountAttribute = "account";

    /// <summary>
    ///     The schema Aurena stores under, matching the one Git Credential Manager used.
    /// </summary>
    internal static SecretSchema CreateSchema()
    {
        var attributes = new SecretSchemaAttribute[32];
        attributes[0] = new SecretSchemaAttribute { name = ServiceAttribute, type = SecretSchemaAttributeType.String };
        attributes[1] = new SecretSchemaAttribute { name = AccountAttribute, type = SecretSchemaAttributeType.String };

        return new SecretSchema
        {
            name = SchemaName,
            // The service attribute already namespaces every entry (SecretStoreNaming), so matching on the
            // schema name as well would only add a second way for a lookup to miss.
            flags = SecretSchemaFlags.DontMatchName,
            attributes = attributes
        };
    }

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr secret_password_lookupv_sync(
        ref SecretSchema schema, IntPtr attributes, IntPtr cancellable, out IntPtr error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int secret_password_storev_sync(
        ref SecretSchema schema, IntPtr attributes, string? collection, string label, string password,
        IntPtr cancellable, out IntPtr error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int secret_password_clearv_sync(
        ref SecretSchema schema, IntPtr attributes, IntPtr cancellable, out IntPtr error);

    // Wipes the secret from memory before freeing, unlike g_free — the reason to use it for the one
    // string that actually holds a password.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void secret_password_free(IntPtr password);

    [DllImport(GLibLibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr g_hash_table_new(IntPtr hashFunc, IntPtr keyEqualFunc);

    [DllImport(GLibLibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void g_hash_table_insert(IntPtr table, IntPtr key, IntPtr value);

    // The plain g_hash_table_new takes no free functions, so destroying the table leaves the keys and
    // values to their owner — us. Pairs with the Marshal.FreeCoTaskMem calls in SecretAttributes.
    [DllImport(GLibLibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void g_hash_table_destroy(IntPtr table);

    [DllImport(GLibLibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void g_error_free(IntPtr error);
}

internal enum SecretSchemaAttributeType
{
    String = 0
}

[Flags]
internal enum SecretSchemaFlags
{
    None = 0,
    DontMatchName = 1 << 1
}

[StructLayout(LayoutKind.Sequential)]
internal struct SecretSchemaAttribute
{
    public string name;
    public SecretSchemaAttributeType type;
}

[StructLayout(LayoutKind.Sequential)]
internal struct SecretSchema
{
    public string name;
    public SecretSchemaFlags flags;

    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
    public SecretSchemaAttribute[] attributes;

    // Reserved slots libsecret requires to be present and zero. Named rather than elided because the
    // struct is passed by reference into native code — the size has to be right.
#pragma warning disable CS0169, IDE0051 // never read; they exist to size the struct
    private readonly int _reserved;
    private readonly IntPtr _reserved1;
    private readonly IntPtr _reserved2;
    private readonly IntPtr _reserved3;
    private readonly IntPtr _reserved4;
    private readonly IntPtr _reserved5;
    private readonly IntPtr _reserved6;
    private readonly IntPtr _reserved7;
#pragma warning restore CS0169, IDE0051
}

// glib's GError: { GQuark domain; gint code; gchar *message; }
[StructLayout(LayoutKind.Sequential)]
internal struct GError
{
    public uint Domain;
    public int Code;
    public IntPtr Message;
}
