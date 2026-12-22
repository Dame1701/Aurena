// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Disposables;
using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Shell;
using Aurena.UI.Icons;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;

namespace Aurena.UI.Common;

public class PlayerTransportViewModel : ViewModelBase
{
    private readonly IAudioPlayService _audioPlayService;
    private readonly CompositeDisposable _busSubscriptions = new();
    private readonly IMemoryMessageBus _messageBus;

    // The progress/seek subsystem: position extrapolation, seek settle-window and crossfade duration
    // maths. This VM owns the bus subscriptions and the 60fps timer (the Avalonia edges) and feeds the
    // tracker through method calls, re-raising the bindable properties from its change events.
    private readonly PlaybackProgressTracker _progress;
    private ShellMode? _shellMode; // null = standard player shell

    public PlayerTransportViewModel(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        IDispatcher dispatcher,
        CrossfadeSettings crossfadeSettings,
        ThemeSettings themeSettings,
        VuMeterViewModel vuMeterViewModel,
        PlaybackWarningViewModel playbackWarningViewModel,
        PlayQueueViewModel playQueue,
        SignalChainViewModel signalChain)
        : base(dispatcher)
    {
        _audioPlayService = audioPlayService;
        VuMeter = vuMeterViewModel;
        PlaybackWarning = playbackWarningViewModel;
        PlayQueue = playQueue;
        SignalChain = signalChain;

        VuBarPitch = Math.Clamp(
            themeSettings.VuBarPitch ?? ThemeSettings.DefaultVuBarPitch,
            ThemeSettings.MinVuBarPitch,
            ThemeSettings.MaxVuBarPitch);

        _progress = new PlaybackProgressTracker(crossfadeSettings);
        _progress.PositionChanged += () => this.RaisePropertyChanged(nameof(Position));
        _progress.TimeLabelsChanged += () =>
        {
            this.RaisePropertyChanged(nameof(ElapsedTime));
            this.RaisePropertyChanged(nameof(TotalTime));
        };
        _progress.SeekingChanged += () =>
        {
            this.RaisePropertyChanged(nameof(IsSeeking));
            this.RaisePropertyChanged(nameof(SeekTooltip));
        };
        // Starts in the standard player shell (null); the host publishes ShellModeChangedEvent on every
        // change (including the initial active-plugin selection), so the shell syncs without any setting.

        _messageBus = messageBus;
        _busSubscriptions.Add(_messageBus.Subscribe<MediaEngineTrackPositionChangedEvent>(TrackPositionChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<MediaEngineSeekRequestedEvent>(SeekRequested));
        _busSubscriptions.Add(_messageBus.Subscribe<MediaPlayerStateChangedEvent>(MediaPlayerStateChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<TrackChangedEvent>(TrackChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<TransitionStartedEvent>(OnTransitionStarted));
        _busSubscriptions.Add(_messageBus.Subscribe<CrossfadeSettingsChangedEvent>(OnCrossfadeSettingsChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<VolumeChangedEvent>(OnVolumeChanged));
        // The mode engaging moves the fader onto a different level entirely, so the displayed value has to
        // be re-read rather than assumed to have carried over.
        _busSubscriptions.Add(_messageBus.Subscribe<AudioOutputFormatChangedEvent>(OnOutputFormatChanged));

        _busSubscriptions.Add(_messageBus.Subscribe<ShellModeChangedEvent>(OnShellModeChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<VuBarPitchChangedEvent>(OnVuBarPitchChanged));
        // A queue change (including the restore on relaunch) can make the Play button live even with no media.
        _busSubscriptions.Add(_messageBus.Subscribe<PlayQueueChangedEvent>(
            _ => OnUi(() => this.RaisePropertyChanged(nameof(CanStartPlayback)))));

        // Whose volume the fader is on is decided by the output, and the output settles before this is
        // built — so it is asked rather than waited for. The strip asks too, and is built first: an answer
        // given to its request lands before these subscriptions exist, which is why this one is its own.
        _messageBus.Publish(new OutputAnnouncementRequestedEvent(EvenIfUnchanged: true));

        PlayPauseCommand = ReactiveCommand.Create(PlayPause);
        SkipPreviousCommand = ReactiveCommand.Create(SkipPrevious);
        SkipNextCommand = ReactiveCommand.Create(SkipNext);
        BackToAlbumCommand = ReactiveCommand.Create(BackToAlbum);
        MuteToggleCommand = ReactiveCommand.Create(MuteToggle);
        CycleLoopCommand = ReactiveCommand.Create(CycleLoop);
    }

    public VuMeterViewModel VuMeter { get; }

    /// <summary>
    ///     Width in DIPs of one bar in the VU meter behind the transport. The meter derives its bar count
    ///     from this and its own width, so a wider window gets more bars rather than wider ones.
    /// </summary>
    public double VuBarPitch
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>The unsupported-track-type warning banner overlaid on the transport.</summary>
    public PlaybackWarningViewModel PlaybackWarning { get; }

    /// <summary>The "Up Next" queue panel behind the transport's queue button.</summary>
    public PlayQueueViewModel PlayQueue { get; }

    /// <summary>The source → output readout under the track title (equaliser caption included).</summary>
    public SignalChainViewModel SignalChain { get; }

    // The order axis, two-way bound to the Shuffle toggle. Independent of the loop mode.
    public bool IsShuffle
    {
        get => _audioPlayService.Shuffle;
        set
        {
            _audioPlayService.Shuffle = value;
            this.RaisePropertyChanged();
            // Shuffle gates whether previous is available (it greys at the start of its heard history;
            // sequential always allows it), so the button must refresh when it toggles.
            this.RaisePropertyChanged(nameof(IsSkipPreviousEnabled));
        }
    }

    private LoopMode Loop => _audioPlayService.Loop;

    // The loop axis surfaced for the tri-state repeat button: the glyph (Repeat vs RepeatOnce), whether the
    // button reads as active (the theme accent-tints a checked toggle's glyph), and the tooltip.
    public IconDescriptor LoopIcon =>
        Loop == LoopMode.One ? PackIconPhosphorIconsKind.RepeatOnce : PackIconPhosphorIconsKind.Repeat;

    public bool IsLooping => Loop != LoopMode.Off;

    public string LoopTooltipTitle => Loop switch
    {
        LoopMode.All => "Repeat all",
        LoopMode.One => "Repeat one",
        _ => "Repeat off"
    };

    public string LoopTooltipDescription => Loop switch
    {
        LoopMode.All => "Loop the whole collection",
        LoopMode.One => "Loop the current track",
        _ => "Play through, then stop"
    };

    public bool IsEnabled => _audioPlayService.State != PlayerState.NoMedia;

    // The Play button is live whenever there is something to play or resume: media is loaded, or the "Up Next"
    // queue holds entries to start from (the case after a relaunch restores a queue with no current track).
    public bool CanStartPlayback => IsEnabled || PlayQueue.HasEntries;

    /// <summary>True while the engine is running a slow seek calculation — drives the transport's seeking animation.</summary>
    public bool IsSeeking => _progress.IsSeeking;

    // Null when idle so no tooltip shows on hover; set only while seeking so hovering the bar
    // explains why it's paused.
    public string? SeekTooltip => IsSeeking ? "Calculating seek position…" : null;

    public string? AlbumTrackName { get; private set; }

    // Both slots read "00:00" (subtle, disabled colour) before any media loads, rather than sitting empty.
    public string ElapsedTime => _progress.ElapsedTime;

    public string TotalTime => _progress.TotalTime;

    public ICommand PlayPauseCommand { get; }

    public ICommand SkipPreviousCommand { get; }

    public ICommand SkipNextCommand { get; }

    public ICommand BackToAlbumCommand { get; }

    public ICommand MuteToggleCommand { get; }

    // Clicking the repeat button issues this command, cycling the loop mode Off → All → One → Off. The
    // button's IsChecked is one-way bound to IsLooping, so the toggle reflects the loop state rather than
    // flipping independently of it.
    public ICommand CycleLoopCommand { get; }

    public bool IsBackButtonVisible => _shellMode?.ShowBackButton ?? true;

    // A shell mode can disable Previous (e.g. a forward-only queue) and gate Next on its own condition
    // (e.g. whether a next queue item exists). The standard player shell (null) allows both. Both still
    // require media to be loaded (IsEnabled). Previous is additionally gated on the active play mode having
    // somewhere to go back to: shuffle greys it at the start of its heard history (see CanSkipPrevious).
    public bool IsSkipPreviousEnabled =>
        IsEnabled && (_shellMode?.AllowSkipPrevious ?? true) && _audioPlayService.CanSkipPrevious;

    public bool IsSkipNextEnabled => IsEnabled && (_shellMode?.AllowSkipNext ?? true);

    public PlayerState State => _audioPlayService.State;

    public float Volume
    {
        get => _audioPlayService.Volume * 100f;
        set
        {
            _audioPlayService.Volume = value / 100f;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(VolumeIcon));
            _messageBus.Publish(new VolumeChangedEvent(
                _audioPlayService.Volume, _audioPlayService.IsMuted, _audioPlayService.VolumeSource));
        }
    }

    /// <summary>
    ///     Whose volume the fader is moving — Aurena's own, or the output device's while bit-perfect
    ///     output is on. The distinction is shown rather than hidden: a fader that has quietly become the
    ///     system volume is a surprise, and on a shared machine an unwelcome one.
    /// </summary>
    public AudioVolumeSource VolumeSource
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = AudioVolumeSource.App;

    /// <summary>
    ///     Whether the fader does anything. Not the same question as whether anything may alter the
    ///     samples: bit-perfect output withdraws Aurena's own volume, and then hands the fader the
    ///     device's — so the control is live in a mode where every other processing control is not.
    /// </summary>
    public bool CanSetVolume => VolumeSource is not AudioVolumeSource.None;

    public bool IsDeviceVolume => VolumeSource is AudioVolumeSource.Device;

    /// <summary>The fader's own description, which changes with whose level it is moving.</summary>
    public string VolumeDescription => VolumeSource switch
    {
        AudioVolumeSource.Device => "Your device's own volume — bit-perfect leaves the audio untouched.",
        AudioVolumeSource.None => "No volume of its own — use your amp.",
        _ => "Set the playback volume"
    };

    /// <summary>
    ///     What the fader is called right now. Naming the device rather than saying "Volume" is the whole
    ///     signal that the control has changed hands — and where there is no level to move at all, the
    ///     title is the only part of that read at a glance: the reason lives in the tooltip, and a
    ///     greyed-out slider is the one control nobody thinks to hover.
    /// </summary>
    public string VolumeTitle => VolumeSource switch
    {
        AudioVolumeSource.Device => "Device volume",

        // The audiophile's word for a device with no attenuator of its own, and the reason this fader is
        // dead — said in two words, where the sentence explaining it would not fit.
        AudioVolumeSource.None => "Fixed output",
        _ => "Volume"
    };

    /// <summary>The mute button's, for the same reason.</summary>
    public string MuteDescription => VolumeSource switch
    {
        AudioVolumeSource.Device => "Mutes your device — bit-perfect leaves the audio untouched.",
        AudioVolumeSource.None => "No volume of its own — use your amp.",
        _ => "Silence the output without losing your level"
    };

    // Speaker glyph reflecting the current level: silent → none, up to half → low, above → high.
    // The muted state shows its own icon (see the view), so this only drives the un-muted button.
    public IconDescriptor VolumeIcon => Volume switch
    {
        <= 0f => PackIconPhosphorIconsKind.SpeakerNone,
        < 50f => PackIconPhosphorIconsKind.SpeakerLow,
        _ => PackIconPhosphorIconsKind.SpeakerHigh
    };

    public bool IsMuted
    {
        get => _audioPlayService.IsMuted;
        set
        {
            _audioPlayService.IsMuted = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(IsNotMuted));
            _messageBus.Publish(new VolumeChangedEvent(
                _audioPlayService.Volume, _audioPlayService.IsMuted, _audioPlayService.VolumeSource));
        }
    }

    public bool IsNotMuted => !_audioPlayService.IsMuted;

    public float Position
    {
        get => _progress.SmoothPosition;
        set
        {
            // If a crossfade is in progress the new track's pipeline hasn't replaced the
            // old one yet, so seeking would land on the wrong track. Commit the crossfade
            // immediately first so the seek lands on the correct (incoming) pipeline.
            if (_progress.IsCrossfadeInProgress)
            {
                _audioPlayService.CommitCrossfade();
            }

            // Move and hold the bar at the target synchronously so the local scrub feels instant. The
            // service also echoes this as a MediaEngineSeekRequestedEvent, but OnSeekRequestedElsewhere
            // skips our own echo — its job is to do the same for seeks requested elsewhere (e.g. Remote Web).
            _audioPlayService.Position = _progress.ToEnginePosition(value);
            _progress.ApplyLocalSeek(value);
        }
    }

    public bool ShowTrackPlayInfo => _audioPlayService.PlayingTrackCollection is not null;

    // ─────────────────────────────────────────────────────────────────────────
    //  Smooth position (driven by the view's frame clock)
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    ///     Whether the bar should be advancing. The view starts and stops its <c>FrameTicker</c> on this:
    ///     requesting animation frames keeps the compositor rendering, so an idle player must stop asking.
    /// </summary>
    public bool SmoothUpdatesActive
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>The bar position as a fraction (0–1), read by the view once per rendered frame.</summary>
    internal double PositionFraction => _progress.SmoothPosition / 100.0;

    public override void Dispose()
    {
        _busSubscriptions.Dispose();
        PlaybackWarning.Dispose();
        base.Dispose();
    }

    /// <summary>Pause smooth position updates while the user is dragging the bar.</summary>
    public void PauseSmoothUpdates(bool pause)
    {
        _progress.PauseSmoothUpdates(pause);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Commands
    // ─────────────────────────────────────────────────────────────────────────

    private void PlayPause()
    {
        switch (State)
        {
            case PlayerState.Paused:
                _audioPlayService.Play();
                return;
            case PlayerState.Playing:
                _audioPlayService.Pause();
                break;
            case PlayerState.NoMedia:
                // Nothing loaded — but a queue (e.g. one restored on relaunch) can be started from its head.
                _messageBus.Publish(new StartPlayQueueRequestedEvent());
                break;
        }
    }

    private void SkipPrevious()
    {
        _audioPlayService.SkipPreviousTrack();
    }

    private void SkipNext()
    {
        // A delegating shell mode (e.g. a jukebox queue) owns the advance — hand it off generically.
        // Otherwise Next is ordinary in-collection navigation.
        if (_shellMode is { DelegatesSkipNext: true } mode)
        {
            _messageBus.Publish(new ShellActionRequestedEvent(mode.Id, ShellAction.SkipNext));
            return;
        }

        _audioPlayService.SkipNextTrack();
    }

    private void MuteToggle()
    {
        IsMuted = !IsMuted;
    }

    // Cycle the loop axis Off → All → One → Off, then refresh the button's glyph, active state and tooltip.
    private void CycleLoop()
    {
        _audioPlayService.Loop = _audioPlayService.Loop switch
        {
            LoopMode.Off => LoopMode.All,
            LoopMode.All => LoopMode.One,
            _ => LoopMode.Off
        };
        this.RaisePropertyChanged(nameof(LoopIcon));
        this.RaisePropertyChanged(nameof(IsLooping));
        this.RaisePropertyChanged(nameof(LoopTooltipTitle));
        this.RaisePropertyChanged(nameof(LoopTooltipDescription));
    }

    private void BackToAlbum()
    {
        var collection = _audioPlayService.PlayingTrackCollection;
        if (collection is null)
        {
            return;
        }

        var pluginName = collection.SourcePluginName;
        if (string.IsNullOrEmpty(pluginName))
        {
            return;
        }

        // Publish a single combined event so the host VM can switch the plugin tab,
        // load the collection, and set the Tracks view atomically — three separate
        // publishes would race because each one runs in its own Task.Run.
        _messageBus.Publish(new NavigateToPlayingCollectionEvent(pluginName, TrackCollectionSnapshot.From(collection)));
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Bus event handlers
    // ─────────────────────────────────────────────────────────────────────────

    private void MediaPlayerStateChanged(MediaPlayerStateChangedEvent e)
    {
        OnUi(() =>
        {
            var playing = e.State == PlayerState.Playing;

            // Restart or freeze the anchor clock so extrapolation continues from the current visual
            // position rather than jumping; drive the 60fps timer alongside it.
            _progress.OnPlayStateChanged(playing);
            SmoothUpdatesActive = playing;

            this.RaisePropertyChanged(nameof(IsEnabled));
            this.RaisePropertyChanged(nameof(CanStartPlayback));
            this.RaisePropertyChanged(nameof(IsSkipPreviousEnabled));
            this.RaisePropertyChanged(nameof(IsSkipNextEnabled));
            this.RaisePropertyChanged(nameof(State));
        });
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        OnUi(() =>
        {
            // Advancing gives shuffle a track to go back to; reaching the start of its history takes it away —
            // so the previous button's availability can change on every track change.
            this.RaisePropertyChanged(nameof(IsSkipPreviousEnabled));

            var track = _audioPlayService.GetTrackFromIndex(e.TrackIndex);
            if (track is null)
            {
                _progress.OnTrackCleared();
                AlbumTrackName = null;
                this.RaisePropertyChanged(nameof(AlbumTrackName));
                this.RaisePropertyChanged(nameof(ShowTrackPlayInfo));
                return;
            }

            _progress.OnTrackChanged(track.Id, track.Duration);

            AlbumTrackName = $"{_audioPlayService.PlayingTrackCollection?.Name} - {track.Name}";
            this.RaisePropertyChanged(nameof(AlbumTrackName));
            this.RaisePropertyChanged(nameof(ShowTrackPlayInfo));

            _audioPlayService.Play();
        });
    }

    private void TrackPositionChanged(MediaEngineTrackPositionChangedEvent e)
    {
        OnUi(() => _progress.OnPositionReported(e.TrackId, e.Position, e.Duration));
    }

    // A seek was requested on the play service (carrying the engine-space target). The tracker moves the
    // bar to it exactly as a local scrub would — but skips our own echo: the Position setter already
    // applied it synchronously, so this only bites for a seek that originated elsewhere (e.g. the Remote
    // Web), where the bar is otherwise left sitting at the old position while the engine renders the seek.
    private void SeekRequested(MediaEngineSeekRequestedEvent e)
    {
        OnUi(() => _progress.OnSeekRequestedElsewhere(e.Position));
    }

    private void OnTransitionStarted(TransitionStartedEvent e)
    {
        OnUi(() => _progress.OnTransitionStarted(e.FadeSeconds > 0));
    }

    private void OnCrossfadeSettingsChanged(CrossfadeSettingsChangedEvent e)
    {
        OnUi(() => _progress.OnCrossfadeSettingsChanged(e.Enabled, e.DurationSeconds));
    }

    private void OnVuBarPitchChanged(VuBarPitchChangedEvent e)
    {
        OnUi(() => VuBarPitch = Math.Clamp(
            e.VuBarPitch ?? ThemeSettings.DefaultVuBarPitch,
            ThemeSettings.MinVuBarPitch,
            ThemeSettings.MaxVuBarPitch));
    }

    private void OnVolumeChanged(VolumeChangedEvent e)
    {
        OnUi(() =>
        {
            this.RaisePropertyChanged(nameof(Volume));
            this.RaisePropertyChanged(nameof(VolumeIcon));
            this.RaisePropertyChanged(nameof(IsMuted));
            this.RaisePropertyChanged(nameof(IsNotMuted));
        });
    }

    // The pipeline settled into (or out of) bit-perfect output, which is what decides whose level the
    // fader is on. Everything about the control is re-read: the value itself is a different number, and
    // what the control claims to do is a different sentence.
    private void OnOutputFormatChanged(AudioOutputFormatChangedEvent e)
    {
        OnUi(() =>
        {
            VolumeSource = e.VolumeSource;
            this.RaisePropertyChanged(nameof(CanSetVolume));
            this.RaisePropertyChanged(nameof(IsDeviceVolume));
            this.RaisePropertyChanged(nameof(VolumeDescription));
            this.RaisePropertyChanged(nameof(VolumeTitle));
            this.RaisePropertyChanged(nameof(MuteDescription));
            this.RaisePropertyChanged(nameof(Volume));
            this.RaisePropertyChanged(nameof(VolumeIcon));
            this.RaisePropertyChanged(nameof(IsMuted));
            this.RaisePropertyChanged(nameof(IsNotMuted));
        });
    }

    private void OnShellModeChanged(ShellModeChangedEvent e)
    {
        OnUi(() =>
        {
            _shellMode = e.Mode;
            this.RaisePropertyChanged(nameof(IsBackButtonVisible));
            this.RaisePropertyChanged(nameof(IsSkipPreviousEnabled));
            this.RaisePropertyChanged(nameof(IsSkipNextEnabled));
        });
    }

    /// <summary>
    ///     Advance the progress extrapolation to this frame. Called from the compositor's frame clock
    ///     rather than a wall-clock timer: the tracker is time-anchored, so it is indifferent to how far
    ///     apart the frames are, and a busy machine simply gets fewer (still correct) updates instead of a
    ///     queue of late ones.
    /// </summary>
    internal void Tick()
        => _progress.Tick(State == PlayerState.Playing, _audioPlayService.IsSeeking);
}