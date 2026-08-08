// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;

namespace Aurena.Tests.Configuration;

// Pins the Media Scan concurrency resolver: presets scale with the CPU but stay monotonic and in range, and
// Manual is clamped (with an unset value falling back to the balanced preset). Asserts shape, not exact core
// counts, so it holds on any machine the suite runs on.
public sealed class MediaScanConcurrencyTests
{
    [Fact]
    public void Physical_core_count_is_between_one_and_logical()
    {
        // Detection either finds real cores or falls back to logical — never zero, never above logical.
        Assert.InRange(MediaScanConcurrency.PhysicalCores, 1, Environment.ProcessorCount);
    }

    [Fact]
    public void Core_split_is_all_or_nothing_and_within_the_physical_count()
    {
        var performance = MediaScanConcurrency.PerformanceCores;
        var efficiency = MediaScanConcurrency.EfficiencyCores;

        Assert.True(performance >= 0 && efficiency >= 0);
        if (performance > 0 || efficiency > 0)
        {
            // A heterogeneous machine reports both halves, and they can't exceed the physical total.
            Assert.True(performance > 0 && efficiency > 0);
            Assert.True(performance + efficiency <= MediaScanConcurrency.PhysicalCores);
        }
    }

    [Fact]
    public void Presets_are_monotonic_and_at_least_one()
    {
        Assert.True(MediaScanConcurrency.Low >= MediaScanConcurrency.Floor);
        Assert.True(MediaScanConcurrency.Low <= MediaScanConcurrency.Medium);
        Assert.True(MediaScanConcurrency.Medium <= MediaScanConcurrency.High);
        Assert.True(MediaScanConcurrency.High <= MediaScanConcurrency.Ceiling);
    }

    [Theory]
    [InlineData(MediaScanConcurrencyMode.Low)]
    [InlineData(MediaScanConcurrencyMode.Medium)]
    [InlineData(MediaScanConcurrencyMode.High)]
    public void Preset_modes_ignore_the_manual_value(MediaScanConcurrencyMode mode)
    {
        // A preset resolves the same whatever manual value is carried alongside it.
        Assert.Equal(
            MediaScanConcurrency.Resolve(mode, manualConcurrency: 1),
            MediaScanConcurrency.Resolve(mode, manualConcurrency: 999));
    }

    [Fact]
    public void Manual_returns_an_in_range_value_unchanged()
    {
        var inRange = MediaScanConcurrency.Ceiling; // always within [Floor, Ceiling]
        Assert.Equal(inRange, MediaScanConcurrency.Resolve(MediaScanConcurrencyMode.Manual, inRange));
    }

    [Fact]
    public void Manual_clamps_above_the_ceiling()
    {
        Assert.Equal(
            MediaScanConcurrency.Ceiling,
            MediaScanConcurrency.Resolve(MediaScanConcurrencyMode.Manual, MediaScanConcurrency.Ceiling + 50));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Manual_with_a_non_positive_value_falls_back_to_the_balanced_preset(int manual)
    {
        // Non-positive is the "unset" sentinel (the stepper never emits it) — resolve to the balanced preset
        // rather than an unusable zero/negative degree of parallelism.
        Assert.Equal(
            MediaScanConcurrency.Medium,
            MediaScanConcurrency.Resolve(MediaScanConcurrencyMode.Manual, manual));
    }

    [Fact]
    public void Resolve_from_settings_matches_the_mode_overload()
    {
        var settings = new MediaScanSettings
        {
            ConcurrencyMode = MediaScanConcurrencyMode.Manual,
            ManualConcurrency = 3
        };

        Assert.Equal(
            MediaScanConcurrency.Resolve(MediaScanConcurrencyMode.Manual, 3),
            MediaScanConcurrency.Resolve(settings));
    }
}
