// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
    private readonly ILogger<AudioOutputCoordinator> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly AudioOutputSettings _settings;

    // Held so Dispose can let go of a static event. One coordinator lives for the process in the app, but
    // nothing about this class promises that, and a handler left on AppDomain outlives every instance.
    private readonly EventHandler _restoreOnExit;

    // The device rate last seen, so a change can be noticed and reported rather than silently re-applied.
    private int _lastDeviceRate;

    // Which device that rate belonged to, so the device being swapped can be told apart from the one we are
    // on being re-tuned. Null until a platform that can answer has answered once.
    private string? _lastDeviceId;

    // Whether the last attempt to take the device was granted. Only meaningful where sole use is a flag
    // rather than an open; where it is an open, the bridge is the one that knows.
    private bool _holdsDeviceExclusively;

    public AudioOutputCoordinator(
        IMemoryMessageBus messageBus,
        IPcmOutputControl bridge,
        AudioOutputSettings settings,
        IOutputDeviceRate deviceRate,
        ILogger<AudioOutputCoordinator> logger)
    {
        _messageBus = messageBus;
        _bridge = bridge;
        _settings = settings;
        _deviceRate = deviceRate;
        _logger = logger;

        _bridge.FormatChanged += OnFormatChanged;
        messageBus.Subscribe<AudioOutputSettingsChangedEvent>(OnSettingsChanged);
        messageBus.Subscribe<MediaEngineTrackChangedEvent>(_ => OnTrackChanged());
        messageBus.Subscribe<OutputDeviceReconcileRequestedEvent>(e => ReconcileDevice(e.DeviceMoved));

        // The platform telling us the device moved. The notification arrives on its own thread, so it is
        // turned into a bus event rather than acted on here — the reconcile writes state this subscriber's
        // lane owns (AURBUS002). Platforms that cannot notify never raise this, and fall back to the
        // per-track re-read below.
        _deviceRate.Changed += OnDeviceReportedChange;

        // A rate chosen in a previous session has never been applied to this one's device. Asked for on the
        // lane rather than done here, for the same reason the notification is. Not a device move: the
        // setting is the authority at start-up, and nobody has touched the hardware yet.
        messageBus.Publish(new OutputDeviceReconcileRequestedEvent(DeviceMoved: false));

        // The device's rate is machine-wide state with no owner, and nothing in this app disposes its
        // singletons — the process simply ends. So the restore is hung on process exit, which covers a
        // normal quit and, honestly, nothing else: a crash or a kill leaves the device where Aurena put it,
        // for the user to change back. That is the deal this feature makes, and it is why it is opt-in.
        _restoreOnExit = (_, _) => RestoreDeviceRate();
        AppDomain.CurrentDomain.ProcessExit += _restoreOnExit;
    }

    public void Dispose()
    {
        _bridge.FormatChanged -= OnFormatChanged;
        _deviceRate.Changed -= OnDeviceReportedChange;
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

        // After the rate, so the sink opens against a device already settled where it is wanted rather than
        // being re-opened and then re-clocked underneath.
        if (swapped)
        {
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
    }

    // Give the hardware back. On a platform that writes the rate that means putting it where it was found;
    // on one that takes the device, it means letting go of it so everything else can play again.
    private void RestoreDeviceRate()
    {
        _bridge.SetExclusiveOutput(0);
        _deviceRate.ReleaseExclusiveUse();
        _holdsDeviceExclusively = false;
        _deviceRate.RestoreOriginalRate();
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
        if (_settings.TakesExclusiveControl)
        {
            _holdsDeviceExclusively = _deviceRate.TryTakeExclusiveUse();
            return;
        }

        _deviceRate.ReleaseExclusiveUse();
        _holdsDeviceExclusively = false;
    }

    // The device's rate is not ours to change and can move under us — a DAC plugged in, a rate changed in
    // Audio MIDI Setup. Re-read it as each track starts: in Match device that re-pins the output to follow
    // it, and in every mode it keeps the readout's last stage honest.
    private void ReconcileDeviceRate()
    {
        var current = _deviceRate.CurrentSampleRate();
        if (current == _lastDeviceRate)
        {
            return;
        }

        _logger.LogInformation("Audio output: device rate is now {Device} Hz (was {Previous})",
            current, _lastDeviceRate);
        _lastDeviceRate = current;

        var pinned = _settings.PinnedOutputRate(current);
        _bridge.ApplyOutputSettings(pinned, _settings.IsBitPerfect);

        // ApplyOutputSettings only announces a change it made to the pipeline; the device moving under an
        // unpinned output changes nothing there and still changes what the user is being told.
        Publish();
    }

    // Republish the bridge's own notification onto the bus so the editor and the transport — which live in
    // another assembly and have no business holding the bridge — can show what the pipeline settled on,
    // alongside the rate the hardware is actually running at.
    private void OnFormatChanged() => Publish();

    private void Publish()
        => _messageBus.Publish(new AudioOutputFormatChangedEvent(
            _bridge.OutputFormat, _bridge.BusFormat, _lastDeviceRate, _bridge.EqualiserOversampled,
            AchievedBitPerfection()));

    /// <summary>
    ///     How much of what bit-perfect output promises is actually happening, assembled from what each
    ///     stage answered rather than from what was asked for.
    ///     <para>
    ///         Three facts, in the order they can fail. The chain is asked for and always granted — nothing
    ///         can refuse to leave elements out. The device's rate is asked for and can be refused, and
    ///         when it is, the system resamples and the mode has failed at its first promise. Sole use is
    ///         asked for last and can be refused by whatever already holds the device, which costs the
    ///         stronger claim but not the weaker one.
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

        var held = _deviceRate.RateControl == AudioDeviceRateControl.RequiresExclusiveOutput
            ? _bridge.ExclusiveOutputHeld
            : _holdsDeviceExclusively;

        return held ? BitPerfectState.BitPerfect : BitPerfectState.Unaltered;
    }
}
