// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
// The entry points and status codes below are derived from Git Credential Manager
// (src/shared/Core/Interop/MacOS/Native/SecurityFramework.cs) — Copyright (c) GitHub, Inc. and
// contributors, MIT License. See docs/THIRD-PARTY-LICENSES.md for the notice.
//
// Trimmed to the generic-password calls a single-secret store needs. GCM also drives SecItemCopyMatching
// to enumerate the keychain, which drags in CoreFoundation dictionaries and their lifetimes; ISecretStore
// addresses one secret at a time, so find/add/modify/delete is the whole surface.
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Aurena.Infrastructure.Security.Native;

// https://developer.apple.com/documentation/security/keychain_services
//
// These are the file-based ("legacy") Keychain APIs rather than the newer data-protection SecItem ones.
// That is deliberate: the data-protection keychain requires an entitlement and a provisioning profile the
// unsigned/ad-hoc builds do not have, whereas the file-based login keychain works for an ordinary desktop
// app. See docs/multi-platform-bundling.md for the signing position.
[SupportedOSPlatform("macos")]
internal static class SecurityFramework
{
    private const string SecurityLib = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundationLib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    internal const int OK = 0;

    // The item is not in the keychain. An ordinary answer for a read or a delete, not a fault.
    internal const int ErrorSecItemNotFound = -25300;

    // The keychain is locked and nothing may prompt to unlock it — what a non-GUI session (ssh, a launchd
    // job) gets. Worth naming so the failure reads as "no keychain here" rather than a bare status code.
    internal const int ErrorSecInteractionNotAllowed = -25308;

    internal const int ErrorSecAuthFailed = -25293;

    // A null keychain reference means the user's default (login) keychain throughout.
    [DllImport(SecurityLib, CharSet = CharSet.Ansi, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int SecKeychainFindGenericPassword(
        IntPtr keychainOrArray,
        uint serviceNameLength,
        string serviceName,
        uint accountNameLength,
        string accountName,
        out uint passwordLength,
        out IntPtr passwordData,
        out IntPtr itemRef);

    [DllImport(SecurityLib, CharSet = CharSet.Ansi, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int SecKeychainAddGenericPassword(
        IntPtr keychain,
        uint serviceNameLength,
        string serviceName,
        uint accountNameLength,
        string accountName,
        uint passwordLength,
        byte[] passwordData,
        out IntPtr itemRef);

    [DllImport(SecurityLib, CharSet = CharSet.Ansi, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int SecKeychainItemModifyAttributesAndData(
        IntPtr itemRef, IntPtr attributeList, uint length, byte[] data);

    [DllImport(SecurityLib, CharSet = CharSet.Ansi, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int SecKeychainItemDelete(IntPtr itemRef);

    // Releases the password buffer handed back by SecKeychainFindGenericPassword.
    [DllImport(SecurityLib, CharSet = CharSet.Ansi, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int SecKeychainItemFreeContent(IntPtr attributeList, IntPtr data);

    // The item reference is a CFTypeRef, so it is released the CoreFoundation way rather than freed.
    [DllImport(CoreFoundationLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void CFRelease(IntPtr reference);
}
