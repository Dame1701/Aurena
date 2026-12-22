// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.Events;
using Aurena.Audio.Pcm;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio;

// Connects the Output settings to the PCM bridge, and reports back what is actually leaving Aurena — and
// what the hardware does with it. Mirrors LoudnessGainCoordinator and AutoEqualiserCoordinator: policy
// lives here, mechanism (caps, element properties, the rebuild) lives in the bridge.
//
// Resolving the mode into a pinned rate is this class's job because only Match device needs to ask the
// world a question: the device's rate is not a setting, it is a fact about the machine that can change
// while Aurena runs. It is re-read whenever a track starts as well as when the settings change, so plugging
// in a DAC or changing the rate in Audio MIDI Setup is picked up by the next track rather than a restart.
//
// The handlers run on this subscriber's serial bus lane, so the cached settings object they mutate is
// lane-confined; the bridge is written through its own lock. The bridge's format notification arrives on
// whichever thread completed the rebuild and is only republished, never used to mutate state here.
internal sealed class AudioOutputCoordinator : IDisposable
{
    private readonly IPcmOutputControl _bridge;
    private readonly IOutputDeviceRate _deviceRate;

    // The device's own volume, which the fader moves while bit-perfect output is on. Held here because the
    // same events that decide the mode decide whether Aurena is in charge of the level.
    private readonly IOutputDeviceVolume _deviceVolume;
    private readonly ILogger<AudioOutputCoordinator> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly AudioOutputSettings _settings;

    // Held so Dispose can let go of a static event. One coordinator lives for the process in the app, but
    // nothing about this class promises that, and a handler left on AppDomain outlives every instance.
    private readonly EventHandler _restoreOnExit;

    // The bus subscriptions, held so shutting down can close this lane before the device is given back.
    private readonly List<IDisposable> _subscriptions;

    // Set once the device is being given back for good. Read from the lane's own handlers, so that a
    // notification already in flight when the subscriptions were closed cannot re-take what was just
    // released; and read by RestoreDeviceRate, so it does not re-open a sink the process is discarding.
    private volatile bool _shuttingDown;

    // The device rate last seen, so a change can be noticed and reported rather than silently re-applied.
    private int _lastDeviceRate;

    // And how wide the samples it is carrying are, 0 for a platform that cannot say. Read rather than
    // assumed for the same reason the rate is: it is the device's answer, and the only thing that can
    // separate a file arriving whole from one quietly cut down to fit.
    private int _lastDeviceWidth;

    // Which device that rate belonged to, so the device being swapped can be told apart from the one we are
    // on being re-tuned. Null until a platform that can answer has answered once.
    private string? _lastDeviceId;

    // Whether the last attempt to take the device was granted. Only meaningful where sole use is a flag
    // rather than an open; where it is an open, the bridge is the one that knows.
    private bool _holdsDeviceExclusively;

    // The last source announced, so the change is logged rather than every republish.
    private AudioVolumeSource _lastVolumeSource = AudioVolumeSource.App;

    // The last announcement made, so an identical one is not made again — see Publish for why that is a
    // correctness guard rather than a saving.
    private AudioOutputFormatChangedEvent? _lastAnnounced;

    public AudioOutputCoordinator(
        IMemoryMessageBus messageBus,
        IPcmOutputControl bridge,
        AudioOutputSettings settings,
        IOutputDeviceRate deviceRate,
        IOutputDeviceVolume deviceVolume,
        ILogger<AudioOutputCoordinator> logger)
    {
        _messageBus = messageBus;
        _bridge = bridge;
        _settings = settings;
        _deviceRate = deviceRate;
        _deviceVolume = deviceVolume;
        _logger = logger;

        // A previous run that ended without restoring — killed, crashed, or force-quit — left the device
        // turned wherever it was last put. The level it was on before that run is the one thing that can
        // undo it, and it only survives because it was written down.
        RecoverDeviceVolumeFromPreviousRun();

        _bridge.FormatChanged += OnFormatChanged;

        // Kept, rather than discarded as a subscription normally is, because shutting down has to be able to
        // stop this lane before it gives the device back — see ShutDown.
        _subscriptions =
        [
            messageBus.Subscribe<AudioOutputSettingsChangedEvent>(OnSettingsChanged),
            messageBus.Subscribe<MediaEngineTrackChangedEvent>(_ => OnTrackChanged(),
                nameof(AudioOutputCoordinator)),
            messageBus.Subscribe<OutputDeviceReconcileRequestedEvent>(e => ReconcileDevice(e.DeviceMoved),
                nameof(AudioOutputCoordinator)),
            messageBus.Subscribe<OutputAnnouncementRequestedEvent>(e => Publish(e.EvenIfUnchanged),
                nameof(AudioOutputCoordinator))
        ];

        // The fader moving the device is the moment its old level becomes something Aurena owes back. The
        // write happens off this lane (the UI, the remote API), so it is the announcement that is listened
        // for rather than the write — which also keeps _settings written only from here (AURBUS002).
        _subscriptions.Add(messageBus.Subscribe<VolumeChangedEvent>(OnVolumeChanged));

        // The platform telling us the device moved. The notification arrives on its own thread, so it is
        // turned into a bus event rather than acted on here — the reconcile writes state this subscriber's
        // lane owns (AURBUS002). Platforms that cannot notify never raise this, and fall back to the
        // per-track re-read below.
        _deviceRate.Changed += OnDeviceReportedChange;
        _deviceVolume.VolumeChanged += OnDeviceVolumeReportedChange;

        // A rate chosen in a previous session has never been applied to this one's device. Asked for on the
        // lane rather than done here, for the same reason the notification is. Not a device move: the
        // setting is the authority at start-up, and nobody has touched the hardware yet.
        messageBus.Publish(new OutputDeviceReconcileRequestedEvent(DeviceMoved: false));

        // The device's rate is machine-wide state with no owner. A normal quit gives it back through
        // ShutDown, where the user can be told it is happening; this stays as the backstop for the exits
        // that never reach it — Environment.Exit from the restart handoff, and anything that ends the
        // process without closing the window. A crash or a kill still leaves the device where Aurena put
        // it, for the user to change back: that is the deal this feature makes, and why it is opt-in.
        _restoreOnExit = (_, _) => RestoreDeviceRate();
        AppDomain.CurrentDomain.ProcessExit += _restoreOnExit;
    }

    public void Dispose() => ShutDown();

    /// <summary>
    ///     Give the machine-wide state back, for good, with nothing left that could take it again.
    ///     <para>
    ///         The order is the whole point. Releasing the device <b>moves the system default off it</b>, and
    ///         that arrives back as a platform notification — which, on a coordinator still listening, is
    ///         read as the device having moved and answered by re-taking it and re-opening the sink. The
    ///         restore then never settles, spends its full <c>SettleTimeout</c> failing to, and leaves the
    ///         device on Aurena's rate: the rate the user started with is lost, and the next run adopts the
    ///         wrong one as the rate to put back. So every way in is closed first, and only then is the
    ///         device let go.
    ///     </para>
    ///     <para>
    ///         Safe to call twice — the restore is a no-op once there is nothing recorded to give back —
    ///         which is what lets the process-exit backstop stay hooked for the exits that never come here.
    ///     </para>
    /// </summary>
    internal void ShutDown()
    {
        _shuttingDown = true;

        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _subscriptions.Clear();

        _bridge.FormatChanged -= OnFormatChanged;
        _deviceRate.Changed -= OnDeviceReportedChange;
        _deviceVolume.VolumeChanged -= OnDeviceVolumeReportedChange;
        AppDomain.CurrentDomain.ProcessExit -= _restoreOnExit;

        RestoreDeviceRate();
    }

    private void OnSettingsChanged(AudioOutputSettingsChangedEvent e)
    {
        _settings.Apply(e.OutputRate, e.TakesExclusiveControl);

        _lastDeviceRate = _deviceRate.CurrentSampleRate();
        var pinned = _settings.PinnedOutputRate(_lastDeviceRate);

        _logger.LogInformation(
            "Audio output: outputRate={Requested} pinnedRate={Pinned} deviceRate={Device}",
            _settings.OutputRate, pinned, _lastDeviceRate);

        _bridge.ApplyOutputSettings(pinned, _settings.IsBitPerfect);

        // Switching the device off puts it back before anything else happens; switching it on takes effect
        // against whatever is playing now rather than waiting for the next track.
        if (_settings.DrivesDeviceRate)
        {
            DriveDeviceToOutput();
        }
        else
        {
            RestoreDeviceRate();
        }

        // Those two lines may have just moved the hardware, which makes the rate read at the top of this
        // method — the one the bridge's format change has already published — the rate the device is
        // leaving. Read it again and report where it ended up. Without this the readout is only ever put
        // right by the platform's notification arriving before the next settings event does, and it stops
        // winning that race as soon as a track is playing.
        ReconcileDeviceRate();
    }

    private void OnDeviceReportedChange()
        => _messageBus.Publish(new OutputDeviceReconcileRequestedEvent(DeviceMoved: true));

    private void OnTrackChanged() => ReconcileDevice(deviceMoved: false);

    // Put the device and the setting back in step. Order matters: move the device first if that is what the
    // setting asks for, so the rate then read and reported is the one the hardware has settled on rather
    // than the one it is leaving.
    //
    // deviceMoved says the platform told us something changed, which is the one case where moving the rate
    // back would be a fight rather than a reconcile — see YieldToTheUser.
    private void ReconcileDevice(bool deviceMoved)
    {
        if (_shuttingDown)
        {
            return;
        }

        // Asked first, because a different device answers the question YieldToTheUser is about to ask: a
        // rate that disagrees because the hardware was swapped is not somebody overruling us.
        var swapped = DeviceSwapped();

        if (deviceMoved && !swapped && YieldToTheUser())
        {
            ReconcileDeviceRate();
            return;
        }

        if (_settings.DrivesDeviceRate)
        {
            DriveDeviceToOutput();
        }

        // Asked again, because driving the hardware can change which device we are addressing. Taking the
        // device is the moment the platform chooses which one to hold, and where a hold was let go and
        // re-taken — a device arrived and the machine now defaults to it — the answer from before the
        // drive is the device being left behind. Read only there, the sink stayed pinned to it.
        swapped |= DeviceSwapped();

        // After the rate, so the sink opens against a device already settled where it is wanted rather than
        // being re-opened and then re-clocked underneath.
        if (swapped)
        {
            // A device we are no longer on is owed its level back, exactly as it is when the mode is
            // switched off — and it has to be given back here, because the record of what it was on is
            // addressed by device and the first write to the new one replaces it.
            RestoreDeviceVolume();
            _bridge.ReopenOutputDevice();
        }

        ReconcileDeviceRate();
    }

    /// <summary>
    ///     Whether the platform is now calling a different device the default — and if so, remember it.
    ///     <para>
    ///         Null is no information, never a change: a platform with no answer would otherwise look like
    ///         it was swapping devices constantly, and one mid-swap would report the move twice. Startup
    ///         records the device without calling it a change, because nothing has moved yet — the sink is
    ///         about to open against whatever is there.
    ///     </para>
    /// </summary>
    private bool DeviceSwapped()
    {
        var current = _deviceRate.CurrentDeviceId();
        if (current is null)
        {
            return false;
        }

        var previous = _lastDeviceId;
        _lastDeviceId = current;
        if (previous is null || previous == current)
        {
            return false;
        }

        // Logged with both ends, because this is the line that answers "why did the sound move" — or, when
        // it is missing, why it did not.
        _logger.LogInformation("Audio output: the default output device changed ({Previous} to {Current})",
            previous, current);
        return true;
    }

    /// <summary>
    ///     Whether someone has just moved the device out from under a rate Aurena was holding — and if so,
    ///     stop holding it.
    ///     <para>
    ///         Changing the rate in the system's own sound settings is a clear instruction, and the previous
    ///         behaviour answered it by putting the rate straight back: the control appeared broken, because
    ///         Aurena was quietly winning an argument the user did not know they were having. The person at
    ///         the machine outranks a stored preference, so the preference gives way and returns to
    ///         following the device.
    ///     </para>
    ///     <para>
    ///         Only where the rate is a property Aurena writes. Where a rate is reached by taking the device
    ///         instead, what this reads is the shared mix format that Aurena never touches — so it never
    ///         matches the rate being held, and treating that as a fight would yield constantly and for
    ///         nothing.
    ///     </para>
    /// </summary>
    private bool YieldToTheUser()
    {
        if (!_settings.DrivesDeviceRate || _deviceRate.RateControl != AudioDeviceRateControl.SetsRateDirectly)
        {
            return false;
        }

        var current = _deviceRate.CurrentSampleRate();
        var held = _bridge.OutputFormat.SampleRate;
        if (current <= 0 || current == held)
        {
            return false; // our own change echoing back, or nothing to disagree about
        }

        _logger.LogInformation(
            "Audio output: the device was set to {Rate} Hz elsewhere — releasing the {Held} Hz rate Aurena "
            + "was holding and following the device instead", current, held);

        // Exclusive use goes with it: it is only ever asked for by bit-perfect output, and bit-perfect is
        // what was just given up.
        _settings.OutputRate = AudioOutputSettings.FollowDevice;
        _settings.TakesExclusiveControl = false;

        // Announced rather than applied quietly: the picker has to stop saying it is forcing a rate, and
        // the choice has to survive a restart. The handler this reaches re-enters with a setting that no
        // longer drives anything, so it settles rather than looping.
        _messageBus.Publish(
            new AudioOutputSettingsChangedEvent(AudioOutputSettings.FollowDevice, TakesExclusiveControl: false));
        return true;
    }

    // Put the hardware on the rate Aurena is sending it. The one thing here that reaches outside the
    // application, so it happens only when a rate was actually asked for — and how it happens is the
    // platform's business, not this method's.
    //
    // Where the device's rate is a shared property (macOS) it is written, and everything else on the
    // machine follows along. Where it is not (Windows, Linux) the only route is to open the device
    // exclusively at that rate, which silences everything else for as long as it is held. Either way a
    // refusal leaves the chain working and converting as it was, and the readout says so.
    private void DriveDeviceToOutput()
    {
        var target = _bridge.OutputFormat.SampleRate;
        if (target <= 0)
        {
            return;
        }

        switch (_deviceRate.RateControl)
        {
            case AudioDeviceRateControl.SetsRateDirectly:
                // Sole use first, where it was asked for: moving the rate and then taking the device would
                // leave a window in which everything else on the machine is still mixed into the output.
                ApplyExclusiveUse();

                if (_deviceRate.CurrentSampleRate() != target && !_deviceRate.TrySetSampleRate(target))
                {
                    _logger.LogInformation(
                        "Audio output: the device would not move to {Rate} Hz — the system keeps converting",
                        target);
                }

                break;

            case AudioDeviceRateControl.RequiresExclusiveOutput:
                _bridge.SetExclusiveOutput(target);
                break;
        }

        // After the rate, always: the format a device carries names a rate too, so a width chosen before
        // the rate had settled would be chosen against the rate being left.
        DriveDeviceWidth();
    }

    /// <summary>
    ///     Ask the hardware to carry the file's own sample width, where the mode is promising it will
    ///     arrive whole.
    ///     <para>
    ///         Only bit-perfect asks. The device's format is machine-wide state, and a mode that is
    ///         converting anyway buys nothing by reconfiguring the hardware — while a mode whose whole
    ///         claim is that nothing altered the samples has to reach this last stage or stop making it.
    ///     </para>
    ///     <para>
    ///         The width is read back rather than inferred from the answer, because "no" and "not as much
    ///         as you asked" are different outcomes and only the readout can tell them apart.
    ///     </para>
    /// </summary>
    private void DriveDeviceWidth()
    {
        if (!_settings.IsBitPerfect)
        {
            return;
        }

        // A float bus has no quantised width to ask the hardware to preserve, and asking for its nominal
        // 32 would push a device into its widest format for a stream that cannot use it.
        var busSamples = _bridge.BusFormat.SampleFormat;
        if (busSamples.IsFloat())
        {
            _lastDeviceWidth = _deviceRate.CurrentSampleWidth();
            return;
        }

        var wanted = busSamples.SignificantBits();
        if (wanted <= 0)
        {
            return;
        }

        if (_deviceRate.CurrentSampleWidth() != wanted)
        {
            _deviceRate.TrySetSampleWidth(wanted);
        }

        _lastDeviceWidth = _deviceRate.CurrentSampleWidth();
        if (_lastDeviceWidth > 0 && _lastDeviceWidth < wanted)
        {
            _logger.LogInformation(
                "Audio output: the device carries {Device} bits and the file has {File} — it is being "
                + "narrowed, so this is not bit-perfect", _lastDeviceWidth, wanted);
        }
    }

    // Give the hardware back. On a platform that writes the rate that means putting it where it was found;
    // on one that takes the device, it means letting go of it so everything else can play again.
    private void RestoreDeviceRate()
    {
        var held = _holdsDeviceExclusively;

        _bridge.SetExclusiveOutput(0);

        // Give it all back BEFORE letting go, because holding the device is what makes it the device being
        // asked about. Releasing a hold moves the system default onto some other output, and every question
        // from that moment on — what rate is this on, does it have a volume control — is answered about
        // whichever device inherited it. Restoring after the release therefore compares the rate we owe
        // against a device that was never ours, finds it already correct, and returns having done nothing,
        // leaving the real device sitting on Aurena's rate. (Seen on a quit: released, then no restore at
        // all, and the DAC left at 44100.) MacHeldOutputDevice states the rule — the id we took is the id
        // we must address — and this is the one path that used to let go of it first.
        //
        // Puts the width back along with the rate — they were taken together, by the one mode that takes
        // either. The reading goes with them: a device we have stopped configuring is one we know nothing
        // about, and a stale width would go on being reported as this one's.
        _deviceRate.RestoreOriginalRate();
        _lastDeviceWidth = 0;
        RestoreDeviceVolume();

        _deviceRate.ReleaseExclusiveUse();
        _holdsDeviceExclusively = false;

        // Letting a device go changes which one the sink should open, exactly as taking it did: the pin is
        // gone and the system's default is the right answer again. Without this the sink stays on a device
        // it was pinned to, which is right until the user unplugs it. On the way out there is no next
        // track to open it for, so the rebuild is pure cost against a pipeline about to be discarded.
        if (held && !_shuttingDown)
        {
            _bridge.ReopenOutputDevice();
        }
    }

    /// <summary>
    ///     Note that the device's level is now Aurena's responsibility, if it has become so. Called after
    ///     the pipeline settles rather than on every fader move: the restore point is read once, on the
    ///     first write, so there is exactly one moment it goes from nothing to something.
    /// </summary>
    private void TrackDeviceVolumeRestorePoint()
    {
        var held = _deviceVolume.VolumeBeforeAurena;
        var recorded = _settings.DeviceVolumeBeforeAurena >= 0f;
        if (held.HasValue == recorded)
        {
            return;
        }

        PublishDeviceVolumeRestorePoint();
    }

    // Give the device's level back and forget it. Paired with the rate rather than separate: they are taken
    // together when the mode engages, so they are given back together when it does not.
    private void RestoreDeviceVolume()
    {
        if (_deviceVolume.VolumeBeforeAurena is null)
        {
            return; // never moved it, so there is nothing to give back and nothing to unrecord
        }

        _deviceVolume.RestoreOriginalVolume();
        PublishDeviceVolumeRestorePoint();
    }

    // Put right what a previous run left behind. Only ever runs at start-up, and only where something was
    // recorded: the recorded level is adopted as this run's restore point and immediately given back, which
    // is the same path a clean exit would have taken.
    private void RecoverDeviceVolumeFromPreviousRun()
    {
        if (_settings.DeviceVolumeBeforeAurena < 0f)
        {
            return;
        }

        _logger.LogInformation(
            "Audio output: a previous run left the device's volume at Aurena's setting — putting it back to {Level:P0}",
            _settings.DeviceVolumeBeforeAurena);

        _deviceVolume.AdoptVolumeBeforeAurena(_settings.DeviceVolumeBeforeAurena);
        RestoreDeviceVolume();
    }

    // The level to give back, written down so it outlives this process. Published on every change rather
    // than only when taken: the null that follows a restore is what stops the next run undoing a level the
    // user has since chosen for themselves.
    private void PublishDeviceVolumeRestorePoint()
    {
        var level = _deviceVolume.VolumeBeforeAurena;
        _settings.DeviceVolumeBeforeAurena = level ?? AudioOutputSettings.NoDeviceVolumeHeld;
        _messageBus.Publish(new DeviceVolumeRestorePointChangedEvent(level));
    }

    // Sole use of the device, where this platform grants it as a flag rather than through the open. Asked
    // for on every reconcile rather than only on the change that turned it on: hog mode is lost when the
    // device goes away and when another process takes it, so the answer is re-asserted each track — which
    // is also what lets a refusal earlier stop being one later.
    //
    // A refusal is not escalated. Playing shared is what the strip then reports, and reporting it is the
    // whole point: the mode's promise is that nothing altered the samples, and this is the stage that can
    // no longer say so.
    private void ApplyExclusiveUse()
    {
        var held = _holdsDeviceExclusively;

        if (_settings.TakesExclusiveControl)
        {
            _holdsDeviceExclusively = _deviceRate.TryTakeExclusiveUse();
        }
        else
        {
            _deviceRate.ReleaseExclusiveUse();
            _holdsDeviceExclusively = false;
        }

        // Taking or giving back a device changes which one the sink should be opening, and a sink already
        // open is opening the wrong one. Taking it moves the system's default off the held device, so a
        // sink that resolved "the default" is now pointed at something else — or at nothing, which is
        // silence. Re-opening is how the pin reaches the element that has to honour it.
        if (_holdsDeviceExclusively != held)
        {
            _bridge.ReopenOutputDevice();
        }
    }

    // The device's rate is not ours to change and can move under us — a DAC plugged in, a rate changed in
    // Audio MIDI Setup. Re-read it as each track starts: in Match device that re-pins the output to follow
    // it, and in every mode it keeps the readout's last stage honest.
    private void ReconcileDeviceRate()
    {
        var current = _deviceRate.CurrentSampleRate();
        if (current != _lastDeviceRate)
        {
            _logger.LogInformation("Audio output: device rate is now {Device} Hz (was {Previous})",
                current, _lastDeviceRate);
            _lastDeviceRate = current;

            var pinned = _settings.PinnedOutputRate(current);
            _bridge.ApplyOutputSettings(pinned, _settings.IsBitPerfect);
        }

        // Announced whether or not the rate moved, and that is the point. ApplyOutputSettings only speaks
        // when it changed the pipeline, so leaving the announcement to a rate change meant every other way
        // this can change went unreported: taking sole use of the device moves neither the rate nor the
        // chain, yet it is what turns "Aurena alters nothing" into "nothing alters this" — and now also
        // what hands the fader the device's own volume. Both were decided here and never said out loud.
        Publish();
    }

    // Republish the bridge's own notification onto the bus so the editor and the transport — which live in
    // another assembly and have no business holding the bridge — can show what the pipeline settled on,
    // alongside the rate the hardware is actually running at.
    // The bridge settled, on whichever thread finished the rebuild. Asked for on the lane rather than
    // announced from here: announcing reads and writes state the lane owns, and doing it from two threads
    // let the later of two announcements win — which, because an identical one is dropped, could leave the
    // strip describing a state the output had already left.
    private void OnFormatChanged() => _messageBus.Publish(new OutputAnnouncementRequestedEvent());

    /// <summary>
    ///     Say what the output is doing — but only when it differs from what was last said.
    ///     <para>
    ///         The guard is load-bearing, not an optimisation. The editor's rate picker binds two-way to a
    ///         list this announcement refreshes, so a ComboBox reacting to its own items being raised writes
    ///         its selection back, which publishes a settings change, which lands here again. Announcing
    ///         unconditionally closed that circuit and the app spun — hundreds of settings changes a second,
    ///         which reads as a hang.
    ///     </para>
    ///     <para>
    ///         Comparing the whole announcement rather than the device's rate is what makes this both safe
    ///         and complete. The rate-only test it replaces was silent about everything else that can
    ///         change without it: taking sole use of the device moves neither the rate nor the chain, yet
    ///         it decides whether the mode's promise is kept and whose volume the fader moves.
    ///     </para>
    /// </summary>
    private void Publish(bool evenIfUnchanged = false)
    {
        var volumeSource = OutputVolumeController.ResolveSource(
            _settings.IsBitPerfect, _deviceVolume.HasVolumeControl);

        var announcement = new AudioOutputFormatChangedEvent(
            _bridge.OutputFormat, _bridge.BusFormat, _lastDeviceRate, _bridge.EqualiserOversampled,
            AchievedBitPerfection(), volumeSource, _lastDeviceWidth);

        if (announcement == _lastAnnounced && !evenIfUnchanged)
        {
            return;
        }

        // Said out loud when it changes, because it is the one thing here the user sees directly — the
        // fader going live, changing its name, or greying out — and the only way to tell "this device has
        // no volume of its own" apart from "the mode never engaged" is to have been told which happened.
        if (volumeSource != _lastVolumeSource)
        {
            _logger.LogInformation(
                "Audio output: the volume fader now moves {Source} (bit-perfect {BitPerfect}, "
                + "device has its own volume control: {HasDeviceVolume})",
                volumeSource, _settings.IsBitPerfect, _deviceVolume.HasVolumeControl);
            _lastVolumeSource = volumeSource;
        }

        if (_lastAnnounced?.BitPerfect != announcement.BitPerfect)
        {
            // The word the strip prints. Logged on every change because it is the mode's whole claim, and
            // a reader comparing what they saw against what was decided needs both ends.
            _logger.LogInformation("Audio output: reporting {State} (device {Device} Hz, bus {Bus} Hz)",
                announcement.BitPerfect, _lastDeviceRate, _bridge.BusFormat.SampleRate);
        }

        _lastAnnounced = announcement;
        _messageBus.Publish(announcement);
    }

    private void OnVolumeChanged(VolumeChangedEvent e)
    {
        if (e.Source is AudioVolumeSource.Device)
        {
            TrackDeviceVolumeRestorePoint();
        }
    }

    // The device's own level moved without us — its knob, or another application while we do not hold it.
    // Arrives on the platform's notification thread, so it is published rather than acted on: the fader
    // re-reads on the event, which is the same path every other volume change already takes.
    private void OnDeviceVolumeReportedChange()
    {
        if (!_settings.IsBitPerfect || !_deviceVolume.HasVolumeControl)
        {
            return; // not the fader's business while Aurena's own volume is the one in play
        }

        if (_deviceVolume.CurrentVolume() is { } level)
        {
            _messageBus.Publish(new VolumeChangedEvent(
                level, _deviceVolume.CurrentMute() ?? false, AudioVolumeSource.Device));
        }
    }

    /// <summary>
    ///     How much of what bit-perfect output promises is actually happening, assembled from what each
    ///     stage answered rather than from what was asked for.
    ///     <para>
    ///         Four facts, in the order they can fail. The chain is asked for and always granted — nothing
    ///         can refuse to leave elements out. The device's rate is asked for and can be refused, and
    ///         when it is, the system resamples and the mode has failed at its first promise. Its width can
    ///         be refused the same way, and a device carrying fewer bits than the file is cutting every
    ///         sample down after the last stage Aurena can see — which is the same failure as a wrong rate
    ///         and is reported as the same thing. Sole use is asked for last and can be refused by whatever
    ///         already holds the device, which costs the stronger claim but not the weaker one.
    ///     </para>
    ///     <para>
    ///         A platform that cannot report the device's rate cannot confirm the second fact, so it never
    ///         reports more than <see cref="BitPerfectState.SystemConverting" /> — saying less than may be
    ///         true, which is the right way round for a claim like this one.
    ///     </para>
    /// </summary>
    private BitPerfectState AchievedBitPerfection()
    {
        if (!_settings.IsBitPerfect)
        {
            return BitPerfectState.Off;
        }

        if (_lastDeviceRate <= 0 || _lastDeviceRate != _bridge.BusFormat.SampleRate)
        {
            return BitPerfectState.SystemConverting;
        }

        // Narrower than the file is a conversion like any other. Wider is not — a 24-bit file in a 32-bit
        // container arrives with every bit intact — and neither is a width we could not read: a platform
        // with no answer is in exactly the position it was in before this was asked, and downgrading on
        // the strength of a measurement never taken would be the same over-claiming in reverse.
        //
        // Nor does a float bus have a width to lose. A decoded lossy stream arrives as float and was never
        // quantised to a depth, so there is no "every bit of the file" to preserve — and reading its
        // nominal 32 as a demand would report every mp3 played in this mode as narrowed.
        var busSamples = _bridge.BusFormat.SampleFormat;
        if (!busSamples.IsFloat() && _lastDeviceWidth > 0 && _lastDeviceWidth < busSamples.SignificantBits())
        {
            return BitPerfectState.SystemConverting;
        }

        var held = _deviceRate.RateControl == AudioDeviceRateControl.RequiresExclusiveOutput
            ? _bridge.ExclusiveOutputHeld
            : _holdsDeviceExclusively;

        return held ? BitPerfectState.BitPerfect : BitPerfectState.Unaltered;
    }
}
