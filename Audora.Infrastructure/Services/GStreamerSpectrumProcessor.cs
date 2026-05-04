// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Globalization;
using System.Text.RegularExpressions;
using Audora.Core.Events;
using Audora.Core.MessageBus;

namespace Audora.Infrastructure.Services;

internal sealed partial class GStreamerSpectrumProcessor
{
    private readonly Lock _lock = new();
    private readonly IMemoryMessageBus _messageBus;
    private float[] _currentLevels = new float[10];
    private float[] _nextLevels = new float[10];

    public GStreamerSpectrumProcessor(IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;
    }

    public void Process(string structStr, bool isNext = false)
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

            float[] merged;
            lock (_lock)
            {
                if (isNext)
                {
                    _nextLevels = levels;
                }
                else
                {
                    _currentLevels = levels;
                }

                merged = new float[10];
                for (var i = 0; i < 10; i++)
                {
                    merged[i] = Math.Max(_currentLevels[i], _nextLevels[i]);
                }
            }

            _messageBus.PublishSync(new SpectrumLevelChangedEvent(merged));
        }
        catch
        {
            /* ignore malformed messages */
        }
    }

    public void PromoteNext()
    {
        lock (_lock)
        {
            _currentLevels = _nextLevels;
            _nextLevels = new float[10];
        }
    }

    public void ClearNext()
    {
        lock (_lock)
        {
            _nextLevels = new float[10];
        }
    }

    [GeneratedRegex(@"magnitude=\(float\)\{\s*([^}]+)\}")]
    private static partial Regex MagnitudeRegex();
}