// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;

namespace Aurena.Audio.GStreamer;

internal sealed partial class GStreamerSpectrumProcessor
{
    private readonly IMemoryMessageBus _messageBus;

    public GStreamerSpectrumProcessor(IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;
    }

    public void Process(string structStr)
    {
        try
        {
            var match = MagnitudeRegex().Match(structStr);
            if (!match.Success)
            {
                return;
            }

            var parts = match.Groups[1].Value
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

            var levels = new float[10];
            for (var i = 0; i < Math.Min(parts.Length, 10); i++)
            {
                if (float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var db))
                {
                    levels[i] = Math.Clamp((db + 80f) / 80f, 0f, 1f);
                }
            }

            // Hand the freshly-allocated array straight to the immutable wrapper — no copy, since
            // this method owns it and keeps no reference after publishing.
            _messageBus.PublishSync(
                new SpectrumLevelChangedEvent(ImmutableCollectionsMarshal.AsImmutableArray(levels)));
        }
        catch
        {
            /* ignore malformed messages */
        }
    }

    [GeneratedRegex(@"magnitude=\(float\)\{\s*([^}]+)\}")]
    private static partial Regex MagnitudeRegex();
}