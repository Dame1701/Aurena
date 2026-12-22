// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using ReactiveUI;

namespace Aurena.UI.Editors;

// Drives the "Media Scan" settings panel: how many analysis groups a deep-loudness sweep measures at once.
// A segmented Low/Medium/High/Manual selector chooses a concurrency preset (resolved from the CPU) or a
// manual core count. The section auto-saves — picking a preset or nudging the core count broadcasts
// MediaScanSettingsChangedEvent, which the host persists and applies to the live singleton the workflow
// engine reads. Mirrors the other host settings sections.
internal class MediaScanSettingsViewModel : ViewModelBase
{
    private readonly bool _loaded;
    private readonly IMemoryMessageBus _messageBus;
    private int _manualConcurrency;
    private MediaScanConcurrencyMode _mode;

    public MediaScanSettingsViewModel() : this(DesignStubs.MessageBus, new MediaScanSettings())
    {
    }

    public MediaScanSettingsViewModel(IMemoryMessageBus messageBus, MediaScanSettings settings)
    {
        _messageBus = messageBus;
        _mode = settings.ConcurrencyMode;
        // Seed the manual value from the stored one, or the balanced preset when unset — so switching to Manual
        // starts from a sensible number rather than zero.
        _manualConcurrency = settings.ManualConcurrency > 0 ? settings.ManualConcurrency : MediaScanConcurrency.Medium;

        var modes = new[]
        {
            (MediaScanConcurrencyMode.Low, "Low"),
            (MediaScanConcurrencyMode.Medium, "Medium"),
            (MediaScanConcurrencyMode.High, "High"),
            (MediaScanConcurrencyMode.Manual, "Manual")
        };
        Levels = modes
            .Select((m, i) => new ConcurrencyLevelItemViewModel(
                m.Item1, m.Item2, SelectMode, i == 0, i == modes.Length - 1))
            .ToArray();

        // Reflect the persisted mode into the strip (fires SelectMode, which is idempotent here). Seeding the
        // selection must not look like a user edit, so persistence stays suppressed until construction is done.
        foreach (var level in Levels)
        {
            level.IsSelected = level.Mode == _mode;
        }

        _loaded = true;
    }

    public IReadOnlyList<ConcurrencyLevelItemViewModel> Levels { get; }

    /// <summary>Lower/upper bounds for the manual stepper — never fewer than one group, never more than cores.</summary>
    public int MinimumConcurrency => MediaScanConcurrency.Floor;

    public int MaximumConcurrency => MediaScanConcurrency.Ceiling;

    /// <summary>The detected logical / physical core counts, shown beside the manual control.</summary>
    public int ProcessorCount => Environment.ProcessorCount;

    public int PhysicalCores => MediaScanConcurrency.PhysicalCores;

    // On a hyperthreaded machine logical > physical; call it out so it's clear why the presets stop short of the
    // logical count. On Apple Silicon (no SMT) the two match and the note collapses to a single figure — and,
    // when the CPU reports a performance/efficiency split, append it so the user sees the fast/slow breakdown.
    public string DetectedCoresText
    {
        get
        {
            var cores = PhysicalCores == ProcessorCount
                ? $"{ProcessorCount} cores detected"
                : $"{ProcessorCount} logical / {PhysicalCores} physical cores detected";

            var performance = MediaScanConcurrency.PerformanceCores;
            var efficiency = MediaScanConcurrency.EfficiencyCores;
            return performance > 0 && efficiency > 0
                ? $"{cores} · {performance} performance, {efficiency} efficiency"
                : cores;
        }
    }

    /// <summary>True only while Manual is selected — the stepper is editable, otherwise it shows the preset value.</summary>
    public bool IsManual => _mode == MediaScanConcurrencyMode.Manual;

    /// <summary>
    ///     Bound to the stepper. In Manual it is the (clamped) user value; for a preset it shows what that preset
    ///     resolves to on this machine — greyed out, since the setter is a no-op unless Manual is active.
    /// </summary>
    public int ConcurrencyValue
    {
        get => IsManual ? _manualConcurrency : MediaScanConcurrency.Resolve(_mode, _manualConcurrency);
        set
        {
            if (!IsManual)
            {
                return;
            }

            var clamped = Math.Clamp(value, MinimumConcurrency, MaximumConcurrency);
            if (clamped == _manualConcurrency)
            {
                return;
            }

            _manualConcurrency = clamped;
            this.RaisePropertyChanged();
            Persist();
        }
    }

    private void SelectMode(MediaScanConcurrencyMode mode)
    {
        _mode = mode;
        this.RaisePropertyChanged(nameof(IsManual));
        this.RaisePropertyChanged(nameof(ConcurrencyValue));
        Persist();
    }

    private void Persist()
    {
        // Nothing to save while the constructor is still seeding the initial selection.
        if (!_loaded)
        {
            return;
        }

        // Persist the manual value regardless of mode so it survives a round-trip through the presets.
        _messageBus.Publish(new MediaScanSettingsChangedEvent(_mode, _manualConcurrency));
    }
}