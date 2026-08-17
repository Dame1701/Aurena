// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
// The entry points and the CREDENTIALW layout below are derived from Git Credential Manager
// (src/shared/Core/Interop/Windows/Native/Advapi32.cs) — Copyright (c) GitHub, Inc. and contributors,
// MIT License. See docs/THIRD-PARTY-LICENSES.md for the notice.
//
// Trimmed to the four calls WindowsCredentialStore makes: GCM's CredEnumerate/CredGetSessionTypes and
// the credential types we never write are gone, because ISecretStore addresses one secret at a time.
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FILETIME = System.Runtime.InteropServices.ComTypes.FILETIME;

namespace Aurena.Infrastructure.Security.Native;

// https://learn.microsoft.com/en-us/windows/win32/api/wincred/
//
// DllImport rather than the source-generated LibraryImport: Win32Credential carries LPWStr string
// fields, which the generator cannot marshal without a hand-written custom marshaller. The layout is
// the one piece of this that cannot be verified off Windows, so it stays byte-identical to the
// declaration GCM has shipped for years rather than being rewritten into a newer idiom.
[SupportedOSPlatform("windows")]
internal static class Advapi32
{
    private const string LibraryName = "advapi32.dll";

    // The credential does not exist. Returned by both CredRead and CredDelete, and the one failure that
    // is an ordinary answer rather than a fault — 'no secret stored' is not an error.
    internal const int ErrorNotFound = 1168;

    // CRED_MAX_CREDENTIAL_BLOB_SIZE from wincred.h (5 * 512). The blob is UTF-16, so this is 1,280
    // characters — far above any password or API key, but a real ceiling worth naming.
    internal const int MaxCredentialBlobBytes = 2560;

    [DllImport(LibraryName, EntryPoint = "CredReadW", CallingConvention = CallingConvention.StdCall,
        CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CredRead(string target, CredentialType type, int reserved, out IntPtr credential);

    [DllImport(LibraryName, EntryPoint = "CredWriteW", CallingConvention = CallingConvention.StdCall,
        CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CredWrite(ref Win32Credential credential, int flags);

    [DllImport(LibraryName, EntryPoint = "CredDeleteW", CallingConvention = CallingConvention.StdCall,
        CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CredDelete(string target, CredentialType type, int flags);

    [DllImport(LibraryName, EntryPoint = "CredFree", CallingConvention = CallingConvention.StdCall,
        CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern void CredFree(IntPtr credential);
}

// Values from wincred.h. Only Generic is ever written — a Generic credential is the store's slot for an
// application secret, which is exactly what ISecretStore holds.
internal enum CredentialType
{
    Generic = 1
}

// Values from wincred.h. LocalMachine keeps the secret across logon sessions on this machine, which is
// what "the user does not re-enter their NAS password after a restart" requires.
internal enum CredentialPersist
{
    LocalMachine = 2
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct Win32Credential
{
    public int Flags;
    public CredentialType Type;
    [MarshalAs(UnmanagedType.LPWStr)] public string TargetName;
    [MarshalAs(UnmanagedType.LPWStr)] public string? Comment;
    public FILETIME LastWritten;
    public int CredentialBlobSize;
    public IntPtr CredentialBlob;
    public CredentialPersist Persist;
    public int AttributeCount;
    public IntPtr Attributes;
    [MarshalAs(UnmanagedType.LPWStr)] public string? TargetAlias;
    [MarshalAs(UnmanagedType.LPWStr)] public string UserName;
}
