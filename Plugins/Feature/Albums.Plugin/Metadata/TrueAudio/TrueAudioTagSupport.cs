// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics.CodeAnalysis;
using TagLib;

namespace Albums.Plugin.Metadata.TrueAudio;

/// <summary>
///     Teaches TagLib about <c>.tta</c>, once per process. Everything that reads or writes tags goes through
///     <c>TagLib.File.Create</c>, so this single call is what makes TTA visible to the scan, the tag writer and
///     the sidecar path alike.
/// </summary>
internal static class TrueAudioTagSupport
{
    // TagLib.FileTypes.Register adds to a plain dictionary and throws ArgumentException ("An item with the
    // same key has already been added. Key: taglib/tta") if the same mime type is registered twice — measured.
    // So this must happen exactly once, and both the host and any test that reads a .tta need to be able to
    // ask for it without knowing whether someone else already has. Lazy gives idempotence and thread safety in
    // one, which matters because xUnit runs test collections in parallel.
    private static readonly Lazy<bool> Registration = new(() =>
    {
        FileTypes.Register(typeof(TrueAudioFile));
        return true;
    }, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Registers the TTA reader if it isn't already. Safe to call from anywhere, any number of times.</summary>
    // TagLib constructs the type through Activator.CreateInstance, which the trimmer cannot see. The
    // DynamicDependency keeps its constructors alive: this project is IsAotCompatible, and without it a
    // trimmed build would register a type whose constructors had been removed.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(TrueAudioFile))]
    public static void Ensure() => _ = Registration.Value;
}
