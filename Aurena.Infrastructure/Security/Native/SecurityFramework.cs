// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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

    // CFStringCreateWithCString's encoding argument. The descriptor is the only string we hand to
    // CoreFoundation, and it is a key we built, so UTF-8 covers it.
    internal const uint CFStringEncodingUtf8 = 0x08000100;

    // SecKeychainPromptSelector with nothing set: the ACL asks for no re-authentication of its own.
    internal const ushort NoKeychainPrompt = 0;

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

    // Builds the access (owner + access-control list) a keychain item is created with. A null trusted
    // list means "just the application creating the item" — the default that costs a prompt to every
    // later build, which is precisely what MacKeychainStore then relaxes.
    [DllImport(SecurityLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int SecAccessCreate(IntPtr descriptor, IntPtr trustedList, out IntPtr accessRef);

    // Every ACL entry on an access, as a CFArray of SecACLRef.
    [DllImport(SecurityLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int SecAccessCopyACLList(IntPtr accessRef, out IntPtr aclList);

    // Rewrites one ACL entry. A null application list is the "any application" form — what
    // `security add-generic-password -A` produces.
    [DllImport(SecurityLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int SecACLSetContents(
        IntPtr acl, IntPtr applicationList, IntPtr description, ushort promptSelector);

    [DllImport(SecurityLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int SecKeychainItemSetAccess(IntPtr itemRef, IntPtr accessRef);

    [DllImport(CoreFoundationLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr CFStringCreateWithCString(IntPtr allocator, byte[] cString, uint encoding);

    [DllImport(CoreFoundationLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint CFArrayGetCount(IntPtr array);

    [DllImport(CoreFoundationLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr CFArrayGetValueAtIndex(IntPtr array, nint index);

    // The item reference is a CFTypeRef, so it is released the CoreFoundation way rather than freed.
    [DllImport(CoreFoundationLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void CFRelease(IntPtr reference);
}