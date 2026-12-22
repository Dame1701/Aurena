// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.Core.MessageBus;
using Aurena.UI.Editors;
using Aurena.UI.Icons;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;
using RetroFormats.Plugin.Events;

namespace RetroFormats.Plugin.Settings;

// The Retro settings editor auto-saves: editing any field persists the whole settings block, with no Apply
// button (text boxes commit on focus-loss). Persistence is suppressed while state is established from outside
// the user — the constructor seed and the live HVSC-path sync (which reflects a change the scan already
// persisted) — so those do not masquerade as edits.
internal class RetroSettingsEditorViewModel : EditorViewModel
{
    private static readonly string[] CiaModelValues = ["Mos6526", "Mos8521", "Mos6526_W4485"];
    private static readonly string[] ClockSpeedValues = ["Pal", "Ntsc", "NtscOld", "Drean", "PalM"];
    private static readonly string[] ClockOptionValues = ["NotKnown", "Always"];
    private static readonly string[] SidModelValues = ["Mos6581", "Mos8580"];
    private static readonly string[] SidOptionValues = ["NotKnown", "Always"];
    private static readonly string[] MixerValues = ["Interpolate", "ResampleInterpolate"];

    private readonly IMemoryMessageBus _messageBus;
    private readonly RetroFormatsSettings _settings;
    private bool _suppressPersist = true;

    public RetroSettingsEditorViewModel(
        IMemoryMessageBus messageBus, RetroFormatsSettings settings, IDispatcher dispatcher)
        : base(dispatcher, messageBus)
    {
        _messageBus = messageBus;
        _settings = settings;

        CiaModelIndex = IndexOf(CiaModelValues, settings.CiaModel);
        ClockSpeedIndex = IndexOf(ClockSpeedValues, settings.ClockSpeed);
        ClockSpeedOptionIndex = IndexOf(ClockOptionValues, settings.ClockSpeedOption);
        SidModelIndex = IndexOf(SidModelValues, settings.SidModel);
        SidModelOptionIndex = IndexOf(SidOptionValues, settings.SidModelOption);
        FilterEnabled = settings.FilterEnabled;
        DigiBoostEnabled = settings.DigiBoostEnabled;
        MixerIndex = IndexOf(MixerValues, settings.Mixer);
        StereoSeparation = settings.StereoSeparation;
        HvscPath = settings.HvscPath;
        StilEnabled = settings.StilEnabled;
        BugListEnabled = settings.BugListEnabled;
        SongLengthEnabled = settings.SongLengthEnabled;
        MinSubsongDurationSeconds = settings.MinSubsongDurationSeconds;
        UseMachineArtwork = settings.UseMachineArtwork;
        AyVolume = settings.AyVolume;
        BeeperVolume = settings.BeeperVolume;
        AyStereoSeparation = settings.AyStereoSeparation;
        DefaultAyLengthSeconds = settings.DefaultAyLengthSeconds;
        DefaultAsapLengthSeconds = settings.DefaultAsapLengthSeconds;

        BrowseHvscCommand =
            ReactiveCommand.CreateFromTask(() => BrowseHvscRequestedAsync?.Invoke() ?? Task.CompletedTask);

        // The HVSC path can be filled in from outside this editor: the library scan auto-detects it and
        // publishes this event. Reflect just that field live, so it appears the moment it is found rather
        // than only after a restart. Only HvscPath — the other fields change solely through this editor,
        // so resyncing them from the event would clobber the user's edits. The scan already persisted this
        // change, so reflecting it must not echo a fresh save back onto the bus.
        SubscribeOnUi<RetroSettingsChangedEvent>(e =>
        {
            _suppressPersist = true;
            HvscPath = e.HvscPath;
            _suppressPersist = false;
        });

        // Auto-save: any settings field changing persists the lot. IsSelected (on the editor base) tracks tab
        // selection rather than a setting, so it's the one bound property excluded.
        Disposables.Add(Changed
            .Where(e => e.PropertyName != nameof(IsSelected))
            .Subscribe(_ => Persist()));

        // Seeding is done; from here on, edits persist.
        _suppressPersist = false;
    }

    public static IReadOnlyList<string> CiaModelNames { get; } =
        ["MOS 6526", "MOS 8521", "MOS 6526 W4485"];

    public static IReadOnlyList<string> ClockSpeedNames { get; } =
        ["PAL", "NTSC", "NTSC Old", "Drean", "PAL-M"];

    public static IReadOnlyList<string> ClockOptionNames { get; } =
        ["Use song setting", "Always use selected"];

    public static IReadOnlyList<string> SidModelNames { get; } =
        ["MOS 6581 (original)", "MOS 8580 (revision 2)"];

    public static IReadOnlyList<string> SidOptionNames { get; } =
        ["Use song setting", "Always use selected"];

    public static IReadOnlyList<string> MixerNames { get; } =
        ["Interpolate", "Resample + Interpolate"];

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.Cpu;
    public override string FriendlyName => "Retro Formats";
    public override string EditorName => "Retro";
    public override bool IsTabEditor => true;

    public int CiaModelIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int ClockSpeedIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int ClockSpeedOptionIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int SidModelIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int SidModelOptionIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool FilterEnabled
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool DigiBoostEnabled
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int MixerIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int StereoSeparation
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string HvscPath
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool StilEnabled
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool BugListEnabled
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool SongLengthEnabled
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int MinSubsongDurationSeconds
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Replace the generic retro tile icon with artwork of the machine(s) the collection targets.
    public bool UseMachineArtwork
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // AY (.ay) mix, percentages. Volumes 0-200 (100 = unity, allowing a quiet source to be boosted);
    // separation 0-100 (0 = mono, as the real Spectrum was).
    public int AyVolume
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int BeeperVolume
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int AyStereoSeparation
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Fallback play time (seconds) for .ay tunes with no declared length. Takes effect on the next rescan.
    public int DefaultAyLengthSeconds
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Fallback play time (seconds) for Atari 8-bit POKEY tunes with no declared length. Next rescan applies it.
    public int DefaultAsapLengthSeconds
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ICommand BrowseHvscCommand { get; }

    public event Func<Task>? BrowseHvscRequestedAsync;

    public void ApplyBrowsedHvscPath(string path)
    {
        HvscPath = path;
    }

    private void Persist()
    {
        if (_suppressPersist)
        {
            return;
        }

        _settings.CiaModel = CiaModelValues[CiaModelIndex];
        _settings.ClockSpeed = ClockSpeedValues[ClockSpeedIndex];
        _settings.ClockSpeedOption = ClockOptionValues[ClockSpeedOptionIndex];
        _settings.SidModel = SidModelValues[SidModelIndex];
        _settings.SidModelOption = SidOptionValues[SidModelOptionIndex];
        _settings.FilterEnabled = FilterEnabled;
        _settings.DigiBoostEnabled = DigiBoostEnabled;
        _settings.Mixer = MixerValues[MixerIndex];
        _settings.StereoSeparation = StereoSeparation;
        _settings.HvscPath = HvscPath;
        _settings.StilEnabled = StilEnabled;
        _settings.BugListEnabled = BugListEnabled;
        _settings.SongLengthEnabled = SongLengthEnabled;
        _settings.MinSubsongDurationSeconds = MinSubsongDurationSeconds;
        _settings.UseMachineArtwork = UseMachineArtwork;
        _settings.AyVolume = AyVolume;
        _settings.BeeperVolume = BeeperVolume;
        _settings.AyStereoSeparation = AyStereoSeparation;
        _settings.DefaultAyLengthSeconds = DefaultAyLengthSeconds;
        _settings.DefaultAsapLengthSeconds = DefaultAsapLengthSeconds;

        _messageBus.PublishLatest(RetroSettingsChangedEvent.From(_settings));
    }

    private static int IndexOf(string[] values, string value)
    {
        var i = Array.IndexOf(values, value);
        return i < 0 ? 0 : i;
    }
}