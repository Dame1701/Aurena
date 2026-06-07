// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Gst;
using Microsoft.Extensions.Logging;
using Uri = System.Uri;

namespace Audora.Infrastructure.Services;

internal sealed class GStreamerPipelineFactory
{
    private readonly ILogger<GStreamerPipelineFactory> _logger;

    public GStreamerPipelineFactory(ILogger<GStreamerPipelineFactory> logger)
    {
        _logger = logger;
    }

    public (Element playbin, Bus bus, Element? audioFilter, Element? equalizer) Build(string filePath)
    {
        var playbin = ElementFactory.Make("playbin", null)
                      ?? throw new Exception("Failed to create GStreamer playbin element");

        playbin["uri"] = Uri.TryCreate(filePath, UriKind.Absolute, out var uri)
                         && uri.Scheme is "http" or "https" or "file"
            ? uri.AbsoluteUri
            : new Uri(Path.GetFullPath(filePath)).AbsoluteUri;

        var bus = playbin.Bus ?? throw new Exception("Failed to get playbin bus");
        bus.AddSignalWatch();

        var equalizer = ElementFactory.Make("equalizer-10bands", null);
        var spectrum = TryBuildSpectrum();

        Element? audioFilter;

        if (equalizer != null && spectrum != null)
        {
            audioFilter = TryBuildAudioFilterBin(equalizer, spectrum) ?? equalizer;
        }
        else
        {
            audioFilter = equalizer;
        }

        return (playbin, bus, audioFilter, equalizer);
    }

    public void AttachAudioFilter(Element playbin, Element? audioFilter)
    {
        if (audioFilter == null)
        {
            return;
        }

        try
        {
            playbin["audio-filter"] = audioFilter;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Audio] Failed to set audio-filter");
        }
    }

    private Element? TryBuildSpectrum()
    {
        try
        {
            var spectrum = ElementFactory.Make("spectrum", null);
            if (spectrum == null)
            {
                return null;
            }

            spectrum["bands"] = (uint)10;
            spectrum["threshold"] = -80;
            spectrum["post-messages"] = true;
            spectrum["interval"] = (ulong)16_000_000; // 16 ms → ~60 fps
            spectrum["message-magnitude"] = true;
            spectrum["message-phase"] = false;

            try
            {
                spectrum["frequency-scale"] = (uint)1;
            }
            catch
            {
                /* older GStreamer — linear spacing is still useful */
            }

            return spectrum;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Spectrum] gst-plugins-good spectrum element unavailable — VU meter disabled");
            return null;
        }
    }

    private Element? TryBuildAudioFilterBin(Element equalizer, Element spectrum)
    {
        try
        {
            var bin = new Bin("audio-processing");
            bin.Add(equalizer);
            bin.Add(spectrum);
            equalizer.Link(spectrum);

            var sinkPad = equalizer.GetStaticPad("sink");
            var srcPad = spectrum.GetStaticPad("src");
            if (sinkPad == null || srcPad == null)
            {
                return null;
            }

            bin.AddPad(new GhostPad("sink", sinkPad));
            bin.AddPad(new GhostPad("src", srcPad));

            return bin;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Spectrum] Could not build audio-filter bin — falling back to equalizer only");
            return null;
        }
    }
}