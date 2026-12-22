// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using TagLib;
using NonContainerFile = TagLib.NonContainer.File;
using NonContainerTag = TagLib.NonContainer.Tag;

namespace Albums.Plugin.Metadata.TrueAudio;

/// <summary>
///     A TagLib reader for TTA (True Audio) files, which TagLibSharp 2.3 does not ship one for — C++ taglib
///     has a TrueAudio reader, the .NET port never gained it. Without this, <c>TagLib.File.Create</c> throws
///     <c>UnsupportedFormatException … (taglib/tta)</c> and a <c>.tta</c> can never be scanned, so it could
///     never be imported and therefore never played — however well GStreamer decodes it.
///     <para>
///         Registered into TagLib's type table by <see cref="TrueAudioTagSupport" />, which is the only thing
///         that has to run for <c>File.Create</c>, the whole scan, the tag writer and the sidecar path to
///         start handling <c>.tta</c> with no further changes.
///     </para>
/// </summary>
// A TTA file is "a stream with an optional tag at each end", which is exactly what TagLib.NonContainer.File
// models: it finds and reads the ID3v2 at the front and the APEv2/ID3v1 at the back on its own, and asks the
// subclass only where the audio starts and what it is. So the whole format-specific part is the 22-byte
// header in TrueAudioStreamHeader. Deliberately built to the same shape as TagLib.WavPack.File — the sibling
// reader for the format most like this one — so it behaves the way the rest of the library does.
//
// Stays internal: TagLib constructs it reflectively through Activator.CreateInstance, which needs public
// *constructors*, not a public type — measured, not assumed.
[SupportedMimeType("taglib/tta", "tta")]
[SupportedMimeType("audio/x-tta")]
internal sealed class TrueAudioFile : NonContainerFile
{
    private ByteVector? headerBlock;

    public TrueAudioFile(string path, ReadStyle propertiesStyle) : base(path, propertiesStyle)
    {
    }

    public TrueAudioFile(string path) : base(path)
    {
    }

    public TrueAudioFile(IFileAbstraction abstraction, ReadStyle propertiesStyle)
        : base(abstraction, propertiesStyle)
    {
    }

    public TrueAudioFile(IFileAbstraction abstraction) : base(abstraction)
    {
    }

    /// <summary>
    ///     Which tag a write lands in when the file has none yet. ID3v2 goes at the front and APEv2/ID3v1 at
    ///     the back, matching where each is found on disk; anything else is refused rather than written
    ///     somewhere a TTA player would not look.
    /// </summary>
    public override Tag? GetTag(TagTypes type, bool create)
    {
        var existing = (Tag as NonContainerTag)?.GetTag(type);
        if (existing != null || !create)
        {
            return existing;
        }

        return type switch
        {
            TagTypes.Id3v2 => StartTag.AddTag(type, Tag),
            TagTypes.Id3v1 => EndTag.AddTag(type, Tag),
            TagTypes.Ape => EndTag.AddTag(type, Tag),
            _ => null
        };
    }

    /// <summary>
    ///     <paramref name="start" /> is past any ID3v2 tag, so this is where the audio — and the TTA1 header —
    ///     actually begins. Read once and held, exactly as WavPack's reader does, so re-reading properties
    ///     doesn't re-read the file.
    /// </summary>
    protected override void ReadStart(long start, ReadStyle propertiesStyle)
    {
        if (headerBlock != null && (propertiesStyle & ReadStyle.Average) == ReadStyle.None)
        {
            return;
        }

        Seek(start);
        headerBlock = ReadBlock(TrueAudioStreamHeader.Size);
    }

    // Ensure there is always a tag to write into, so `file.Tag.Title = …; file.Save()` works on a file that
    // arrived with no tag at all. APEv2 is the one created: it is what ffmpeg — and so most TTA files made
    // this century — already carry, it is what the sibling WavPack reader creates for the same reason, and it
    // appends rather than forcing the whole file to be rewritten to make room at the front. An ID3v2 tag is
    // still read, and still written when asked for by name.
    //
    // Runs after both ends have been read, so it can only add a tag the file does not already have. The
    // library's documented way to undo it: file.RemoveTags(file.TagTypes & ~file.TagTypesOnDisk).
    protected override void ReadEnd(long end, ReadStyle propertiesStyle)
        => GetTag(TagTypes.Ape, true);

    protected override Properties ReadProperties(long start, long end, ReadStyle propertiesStyle)
        => new(TimeSpan.Zero, new TrueAudioStreamHeader(headerBlock, end - start));
}
