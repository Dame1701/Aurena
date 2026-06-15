// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace Aurena;

// macOS shows a generic executable icon in the Dock when the app runs unbundled — launched from an IDE
// in Debug or via `dotnet run` — because there is no .app bundle/Info.plist to supply one. Set it
// explicitly at runtime through NSApplication's setApplicationIconImage: so the Aurena icon appears in
// every launch mode. No-op on other platforms; purely cosmetic, so any failure is swallowed.
internal static class MacDockIcon
{
    private const string IconUri = "avares://Aurena/Assets/aurena-icon.png";
    private const string ObjC = "/usr/lib/libobjc.dylib";

    public static void TrySetFromAssets()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        try
        {
            byte[] bytes;
            using (var stream = AssetLoader.Open(new Uri(IconUri)))
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                bytes = memory.ToArray();
            }

            // initWithBytes:length: copies the buffer, so the unmanaged copy can be freed immediately.
            var buffer = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, buffer, bytes.Length);

                var data = objc_msgSend(
                    objc_msgSend(objc_getClass("NSData"), Sel("alloc")),
                    Sel("initWithBytes:length:"), buffer, (nuint)bytes.Length);

                var image = objc_msgSend(
                    objc_msgSend(objc_getClass("NSImage"), Sel("alloc")),
                    Sel("initWithData:"), data);

                if (image == IntPtr.Zero)
                {
                    return;
                }

                var app = objc_msgSend(objc_getClass("NSApplication"), Sel("sharedApplication"));
                objc_msgSend(app, Sel("setApplicationIconImage:"), image);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            // Dock icon is cosmetic — never let it affect startup.
        }
    }

    private static IntPtr Sel(string name)
    {
        return sel_registerName(name);
    }

    [DllImport(ObjC)]
    private static extern IntPtr objc_getClass(string name);

    [DllImport(ObjC)]
    private static extern IntPtr sel_registerName(string name);

    [DllImport(ObjC)]
    private static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector);

    [DllImport(ObjC)]
    private static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector, IntPtr arg1);

    [DllImport(ObjC)]
    private static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector, IntPtr arg1, nuint arg2);
}