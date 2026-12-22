// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer.Native;
using Aurena.Core;
using Microsoft.Extensions.Logging;
using Element = Gst.Element;
using ElementFactory = Gst.ElementFactory;
using TagList = Gst.TagList;

namespace Albums.Plugin.Engine;

// Reads what the playing file actually is -- codec, rate, width, channels -- off the pipeline already playing it.
//
// playbin's audio-filter is the last point in its chain that still sees the decoder's own output: everything
// past it has been converted to the bus's float and upmixed to stereo. An identity is pure passthrough, so
// holding one there costs nothing and makes the file's real format readable without a second pipeline over the
// same file. Install Element as playbin's audio-filter, then feed it the pipeline's tag messages and ask it to
// report when the pipeline reaches preroll.
//
// Everything here runs on the one GLib loop thread that delivers bus messages, so it needs no lock of its own.
// The element is kept in a field rather than dropped after it is installed: left to go out of scope, its wrapper
// is finalized at some later GC and the reference released from there, on the GLib loop. Deterministic release
// in Dispose is the point -- a leaked element keeps its pads, and their parent.
//
// The pad, its caps and the tags are read through Aurena's own binding (GStreamer/Native). The element itself
// stays a gstreamer-sharp object for now, because AlbumPcmProvider installs it into a playbin built with that
// binding; the pad is reached through the element's raw handle until the provider moves over too.
internal sealed class SourceFormatProbe : IDisposable
{
    private readonly ILogger _logger;
    private readonly GstPad? _pad;
    private string? _codecTag;
    private string? _containerTag;
    private AudioSourceFormat? _reported;

    public SourceFormatProbe(ILogger logger)
    {
        _logger = logger;
        Element = ElementFactory.Make("identity", "source-probe")
                  ?? throw new InvalidOperationException("Failed to create GStreamer identity element");

        // Taken once and held: each get/dispose cycle of a static pad leaves the element's reference count
        // one higher than it found it, so asking per message would leak a reference per bus message.
        _pad = GstPad.GetStaticPad(Element.Handle, "sink");
    }

    /// <summary>The passthrough element to install as playbin's audio-filter.</summary>
    public Element Element { get; }

    /// <summary>
    ///     Raised once per distinct answer: the codec tag and the negotiated caps arrive in either order, so an
    ///     early report carrying only the stream is followed by a fuller one when the tag lands.
    /// </summary>
    public event Action<AudioSourceFormat>? Resolved;

    // The references we were handed for the element and its pad, released now the pipeline is stopped and no
    // handler can still be reading caps through them. Pad first: it holds one on its element.
    public void Dispose()
    {
        _pad?.Dispose();
        Element.Dispose();
    }

    // Takes what a tag message says about the stream, then reports if that completes the answer.
    public void NoteTags(TagList tags) => NoteTags(GstTagListView.Borrow(tags.Handle));

    internal void NoteTags(GstTagListView tags)
    {
        if (tags.TryGetString(GstTagListView.AudioCodec, out var codec) && !string.IsNullOrWhiteSpace(codec))
        {
            _codecTag = codec;
        }

        // A container of raw PCM has no codec to decode and so posts no audio-codec tag at all -- an AIFF names
        // itself only here. Kept as the fallback rather than the answer; PipelineSourceFormat reads it only when
        // there is no codec tag.
        if (tags.TryGetString(GstTagListView.ContainerFormat, out var container)
            && !string.IsNullOrWhiteSpace(container))
        {
            _containerTag = container;
        }

        Report();
    }

    // Reports only when the answer changes, so whichever half lands second is what completes it. Called as the
    // pipeline reaches PAUSED (preroll finished, so the probe pad now carries the file's own format) and
    // PLAYING (for a provider built straight into a running pipeline).
    public void Report()
    {
        if (_pad is null)
        {
            return;
        }

        // Transfer-full: this reference is ours to release, and the structure below is borrowed from it --
        // so every field must be read before the caps go, not after.
        using var caps = _pad.GetCurrentCaps();
        if (caps is null || !caps.TryGetStructure(0, out var structure))
        {
            return;
        }

        if (!structure.TryGetInt("rate", out var rate) || !structure.TryGetInt("channels", out var channels))
        {
            return;
        }

        var source = PipelineSourceFormat.From(_codecTag, _containerTag, structure.GetString("format"), rate, channels);
        if (source is null || source == _reported)
        {
            return;
        }

        _reported = source;
        _logger.LogDebug("Album provider: source is {Source}", source);
        Resolved?.Invoke(source.Value);
    }
}
