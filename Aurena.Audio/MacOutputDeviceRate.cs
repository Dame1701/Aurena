// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Aurena.Core;
using Aurena.Core.Configuration;
using Microsoft.Extensions.Logging;
using static Aurena.Audio.MacCoreAudio;

namespace Aurena.Audio;

// Reads the default output device's nominal rate from CoreAudio.
//
// This is the rate Audio MIDI Setup shows, and it is the one that matters: GStreamer's osxaudiosink never
// changes it. Whatever rate the pipeline runs at, CoreAudio converts to this before the hardware hears it —
// verified by playing a 96 kHz pipeline while the device stayed at 48 kHz — so a 96 kHz file is NOT reaching
// a 48 kHz device at 96 kHz, however much of the chain says otherwise.
//
// Queried on demand rather than watched: a rate change is a deliberate act in another application, the call
// is a couple of microseconds, and the moments that matter (a track starting, a setting changing) already
// ask. A failed query reports 0 — "unknown" — and never throws at a caller.
[SupportedOSPlatform("macos")]
internal sealed class MacOutputDeviceRate : IOutputDeviceRate, IDisposable
{
    // CoreAudio applies a rate change asynchronously — the set returns before the device has moved — so the
    // answer to "did it work" is the rate read back, not the status code. A device that has not caught up
    // within this is treated as having refused.
    private static readonly TimeSpan SettleTimeout = TimeSpan.FromMilliseconds(800);

    private readonly ILogger<MacOutputDeviceRate> _logger;

    // Held for the life of this object because CoreAudio keeps the raw function pointer: let the delegate be
    // collected and the next notification calls into freed memory.
    private readonly MacCoreAudio.PropertyListener _listener;
    private readonly Lock _listenerLock = new();

    private readonly Lock _restoreLock = new();

    // The machine's audio line-up as it was when the device was taken, so a device that has arrived since
    // can be told from one that was always there. Written from the bus lane and read from CoreAudio's
    // notification thread, hence the lock.
    private readonly Lock _deviceListLock = new();
    private IReadOnlySet<uint> _devicesWhenHeldTaken = new HashSet<uint>();

    // The device we are currently listening to, so its listener can be moved when the default device changes.
    private uint _listeningDevice;
    private bool _isDisposed;

    private readonly MacHeldOutputDevice _device;

    public MacOutputDeviceRate(MacHeldOutputDevice device, ILogger<MacOutputDeviceRate> logger)
    {
        _device = device;
        _logger = logger;
        _listener = OnPropertyChanged;

        // Two things can change the answer: the rate of the device we are on, and which device that is.
        // The first listener moves with the default device; the second is what tells us to move it.
        Watch(SystemObject, DefaultOutputDevice);
        WatchCurrentDevice();
    }

    public event Action? Changed;

    // The rate the machine was on before Aurena first moved it, so it can be put back. Held from the first
    // change onwards rather than re-read, because every later reading is one of ours.
    private int _rateBeforeAurena;

    // And the stream format it was carrying, for the same reason and with the same lock. Null until the
    // width has actually been changed — a device already wide enough is never written to, and so is never
    // owed anything back.
    private AudioStreamBasicDescription? _formatBeforeAurena;

    // Which device Aurena holds lives in MacHeldOutputDevice, shared with the volume query — both have to
    // address the device we took rather than whichever is default now, because taking one can move the
    // system's default off it.

    // CoreAudio's four-character selector codes, as the header spells them.

    public AudioDeviceRateControl RateControl => AudioDeviceRateControl.SetsRateDirectly;

    public int CurrentSampleRate()
    {
        try
        {
            if (!_device.TryGetTarget(out var deviceId))
            {
                return 0;
            }

            var address = Address(NominalSampleRate);
            var size = (uint)sizeof(double);
            if (AudioObjectGetPropertyData(deviceId, ref address, 0, IntPtr.Zero, ref size, out double rate) != 0)
            {
                return 0;
            }

            // CoreAudio reports the rate as a double (44100.0). A device mid-change can report 0 or a
            // nonsensical value; anything outside the audible-hardware range is treated as not knowing.
            return rate is > 1000 and < 800000 ? (int)Math.Round(rate) : 0;
        }
        catch (Exception ex)
        {
            // A readout is never worth taking playback down with it.
            _logger.LogDebug(ex, "CoreAudio: could not read the output device's sample rate");
            return 0;
        }
    }

    // Which device that rate belongs to. CoreAudio's own object id: ephemeral — it means nothing across a
    // reboot and is never shown — but two live devices never share one, which is all a caller comparing
    // this with the last one read needs. Unplugging the monitor and plugging it back in is exactly the case
    // this exists for: the default moves back, the id changes, and the sink is re-opened against it.
    public string? CurrentDeviceId()
        => _device.TryGetTarget(out var deviceId) ? deviceId.ToString() : null;

    // The rates the hardware actually offers — the list Audio MIDI Setup shows. Reported as ranges, almost
    // always one degenerate range per rate; see CoreAudioRates.
    public IReadOnlyList<int> SupportedSampleRates()
    {
        var buffer = IntPtr.Zero;
        try
        {
            if (!_device.TryGetTarget(out var deviceId))
            {
                return [];
            }

            var address = Address(AvailableNominalSampleRates);
            if (AudioObjectGetPropertyDataSize(deviceId, ref address, 0, IntPtr.Zero, out var size) != 0
                || size == 0)
            {
                return [];
            }

            buffer = Marshal.AllocHGlobal((int)size);
            if (AudioObjectGetPropertyData(deviceId, ref address, 0, IntPtr.Zero, ref size, buffer) != 0)
            {
                return [];
            }

            // AudioValueRange is two Float64s: the low and high ends of one range the device accepts.
            var count = (int)(size / (sizeof(double) * 2));
            var ranges = new (double Minimum, double Maximum)[count];
            for (var i = 0; i < count; i++)
            {
                var offset = i * sizeof(double) * 2;
                ranges[i] = (
                    Marshal.PtrToStructure<double>(buffer + offset),
                    Marshal.PtrToStructure<double>(buffer + offset + sizeof(double)));
            }

            return CoreAudioRates.FromRanges(ranges, AudioOutputSettings.StandardSampleRates);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio: could not read the output device's available sample rates");
            return [];
        }
        finally
        {
            if (buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    public bool TrySetSampleRate(int sampleRate)
    {
        if (sampleRate <= 0)
        {
            return false;
        }

        try
        {
            var current = CurrentSampleRate();
            if (current == sampleRate)
            {
                return true; // already there — nothing to change, and nothing to restore later
            }

            if (!_device.TryGetTarget(out var deviceId))
            {
                return false;
            }

            RememberRateBeforeAurena(current);

            var address = Address(NominalSampleRate);
            double requested = sampleRate;
            var status = AudioObjectSetPropertyData(
                deviceId, ref address, 0, IntPtr.Zero, sizeof(double), ref requested);
            if (status != 0)
            {
                // The commonest reason by far: the hardware does not offer this rate. Built-in speakers
                // often run 48 kHz and nothing else.
                _logger.LogInformation(
                    "CoreAudio: the output device refused {Rate} Hz (status {Status}) — staying at {Current} Hz",
                    sampleRate, status, current);
                return false;
            }

            if (!WaitForRate(sampleRate))
            {
                _logger.LogInformation(
                    "CoreAudio: the output device accepted {Rate} Hz but did not settle there", sampleRate);
                return false;
            }

            _logger.LogInformation("CoreAudio: output device moved from {Previous} Hz to {Rate} Hz",
                current, sampleRate);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio: could not set the output device to {Rate} Hz", sampleRate);
            return false;
        }
    }

    /// <summary>
    ///     How wide the samples the device is carrying are, from the stream's physical format — the
    ///     property that decides what the converter is actually handed, as distinct from the nominal rate
    ///     that decides how fast.
    /// </summary>
    public int CurrentSampleWidth()
    {
        try
        {
            if (!TryGetOutputStream(out var streamId) || !TryReadPhysicalFormat(streamId, out var format))
            {
                return 0;
            }

            // An encoded passthrough format has no sample width to report, and reading its flags as one
            // would invent a number. Unknown is the honest answer.
            return format.FormatId == LinearPcm ? CoreAudioPhysicalFormats.CarryingBits(format) : 0;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio: could not read the output stream's physical format");
            return 0;
        }
    }

    /// <summary>
    ///     Put the output stream in a format at least <paramref name="significantBits" /> wide, so a file
    ///     is not narrowed on the way to the converter.
    ///     <para>
    ///         The last stage of bit-perfect output, and the one that used to be missing. Hog mode stops
    ///         everything else mixing into the device and the nominal rate stops it resampling; neither
    ///         touches the width, so a device left configured at sixteen bits — which is where a great many
    ///         sit, because that is what Audio MIDI Setup defaults them to — quietly cut a 24-bit file down
    ///         while every stage above reported the file intact.
    ///     </para>
    ///     <para>
    ///         A device already carrying enough bits is left alone rather than narrowed to fit. Padding is
    ///         lossless, so there is nothing to gain by moving it, and something to lose: the format would
    ///         be rewritten on every track whose width differed from the last.
    ///     </para>
    /// </summary>
    public bool TrySetSampleWidth(int significantBits)
    {
        if (significantBits <= 0)
        {
            return false;
        }

        try
        {
            if (!TryGetOutputStream(out var streamId) || !TryReadPhysicalFormat(streamId, out var current))
            {
                return false;
            }

            if (current.FormatId == LinearPcm
                && CoreAudioPhysicalFormats.CarryingBits(current) >= significantBits)
            {
                return true; // already carries every bit — nothing to change, and nothing to restore later
            }

            // The rate the format is chosen for is the one the device has already been moved to, which is
            // why this runs after TrySetSampleRate rather than beside it: a format carries a rate too, and
            // one chosen against the rate we are leaving would move the device back as it was written.
            var rate = CurrentSampleRate();
            if (rate <= 0)
            {
                return false;
            }

            var offered = ReadAvailablePhysicalFormats(streamId);
            if (CoreAudioPhysicalFormats.Best(offered, rate, significantBits, current.ChannelsPerFrame)
                is not { } wanted)
            {
                _logger.LogInformation(
                    "CoreAudio: the output stream offers no {Bits}-bit format at {Rate} Hz — leaving it "
                    + "carrying {Current} bits", significantBits, rate, current.BitsPerChannel);
                return false;
            }

            RememberFormatBeforeAurena(current);

            var address = Address(PhysicalFormat);
            var requested = wanted;
            var status = AudioObjectSetPropertyData(
                streamId, ref address, 0, IntPtr.Zero,
                (uint)Marshal.SizeOf<AudioStreamBasicDescription>(), ref requested);
            if (status != 0)
            {
                _logger.LogInformation(
                    "CoreAudio: the output stream refused a {Bits}-bit format (status {Status}) — staying "
                    + "at {Current}", wanted.BitsPerChannel, status, current.BitsPerChannel);
                return false;
            }

            // Applied asynchronously, exactly as a rate change is, so the answer is the read-back rather
            // than the status.
            if (!WaitForWidth(streamId, (int)wanted.BitsPerChannel))
            {
                _logger.LogInformation(
                    "CoreAudio: the output stream accepted {Bits} bits but did not settle there",
                    wanted.BitsPerChannel);
                return false;
            }

            _logger.LogInformation(
                "CoreAudio: output stream moved from {Previous}-bit to {Bits}-bit for a {Wanted}-bit file",
                current.BitsPerChannel, wanted.BitsPerChannel, significantBits);

            // Wider than asked for is success — every bit of the file arrives. Narrower is the device
            // having nothing better, and the caller needs to know so it stops saying "bit-perfect".
            return wanted.BitsPerChannel >= significantBits;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio: could not set the output stream to {Bits} bits", significantBits);
            return false;
        }
    }

    /// <summary>
    ///     Take CoreAudio's hog mode on the default output device, which is macOS's sole-use flag: the
    ///     device answers only this process until it is given back.
    ///     <para>
    ///         It is what makes bit-perfect a fact rather than a likelihood here. Matching the device's
    ///         nominal rate stops it resampling, but the HAL still mixes: the system volume, a notification
    ///         sound and anything else playing all reach the hardware through the same summing stage, and
    ///         none of that is visible from inside this process. Holding the device is what removes them.
    ///     </para>
    ///     <para>
    ///         Not the whole of the claim on its own: the device's <i>physical</i> format — its width — is
    ///         a separate property, and a device configured narrower than the file narrows it however
    ///         exclusively it is held. <see cref="TrySetSampleWidth" /> is the half that closes that.
    ///     </para>
    /// </summary>
    public bool TryTakeExclusiveUse()
    {
        var ours = Environment.ProcessId;

        try
        {
            // Asked again while already holding one — the reconcile does this on every track and every
            // device notification. It must be answered from the device we HOLD, never by resolving the
            // default again: taking a device moves the system's default off it, so the second question
            // would be about a different device (or none) and we would report having lost one we still
            // have. That is what left the transport stuck on "shared" a few milliseconds after correctly
            // saying "Bit-perfect".
            // The device to take, where letting go of one has already decided it. Kept rather than asked
            // for again below: releasing a device can move the machine's default a second time, so a
            // question asked after the release is one our own release has changed the answer to.
            uint? arrivedDevice = null;

            var alreadyHeld = _device.Held;
            if (alreadyHeld != 0)
            {
                // Except when the machine has started defaulting to a device that was not there before,
                // which is somebody plugging one in. Holding is what hides that: every question here is
                // answered from the device we took, so the new one is invisible and the sink, the rate and
                // the fader all carry on describing the device being left behind.
                if (TryFindArrivedDevice(out var arrived))
                {
                    _logger.LogInformation(
                        "CoreAudio: the machine now defaults to output device {Arrived}, which was not "
                        + "here before — letting go of {Held} to take it", arrived, alreadyHeld);
                    arrivedDevice = arrived;
                    ReleaseExclusiveUse();
                }
                else if (ReadHogOwner(alreadyHeld) == ours)
                {
                    return true;
                }
                else
                {
                    // Still recorded as ours but the device disagrees — it went away, or something took it
                    // from us. Drop the stale hold so the default below is resolved afresh.
                    _device.Release();
                }
            }

            // Only now the default, and only because nothing is held: this is the moment the device to
            // hold is chosen, and after it every question follows the one taken.
            uint deviceId;
            if (arrivedDevice is { } arrivedId)
            {
                deviceId = arrivedId;
            }
            else if (!TryGetDefaultOutputDevice(out deviceId))
            {
                return false;
            }

            var holder = ReadHogOwner(deviceId);
            if (holder == ours)
            {
                _device.Hold(deviceId); // ours from a previous take whose record was lost
                RememberTheLineUp(holding: true);
                return true;
            }

            if (holder >= 0)
            {
                _logger.LogInformation(
                    "CoreAudio: another process (pid {Pid}) already holds the output device — playing shared",
                    holder);
                return false;
            }

            var address = Address(HogMode);
            var requested = ours;
            var status = AudioObjectSetPropertyData(
                deviceId, ref address, 0, IntPtr.Zero, sizeof(int), ref requested);

            // The status is not the answer: hog mode is granted by the device writing its own pid back, and
            // a zero status with somebody else's pid in the property is a refusal like any other.
            if (status != 0 || ReadHogOwner(deviceId) != ours)
            {
                _logger.LogInformation(
                    "CoreAudio: the output device would not be taken exclusively (status {Status}) — "
                    + "playing shared", status);
                return false;
            }

            _device.Hold(deviceId);
            RememberTheLineUp(holding: true);
            _logger.LogInformation("CoreAudio: holding output device {Device} exclusively", deviceId);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio: could not take the output device exclusively");
            return false;
        }
    }

    /// <summary>
    ///     Give the device back. Addressed by the id we took rather than by whichever device is default
    ///     now: the default can move while we hold one, and releasing the wrong device would leave ours
    ///     held for as long as the process lives — which for a machine-wide flag means until it is killed.
    /// </summary>
    public void ReleaseExclusiveUse()
    {
        var held = _device.Release();
        RememberTheLineUp(holding: false);
        if (held == 0)
        {
            return;
        }

        try
        {
            var address = Address(HogMode);
            var release = -1;
            AudioObjectSetPropertyData(held, ref address, 0, IntPtr.Zero, sizeof(int), ref release);
            _logger.LogInformation("CoreAudio: released the output device");
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio: could not release the output device");
        }
    }

    /// <summary>
    ///     Whether the machine has started defaulting to a device that was not there when we last looked —
    ///     which is somebody plugging one in, and nothing else.
    ///     <para>
    ///         "The default is not the device we hold" cannot be the question: taking a device under hog
    ///         mode is what moves the default off it, so that is true for as long as a hold lasts. Acting
    ///         on it would let go of the device just taken, take the fallback, be moved off that in turn,
    ///         and never settle. What separates an arrival from that fallback is that the fallback is
    ///         always a device already on the machine.
    ///     </para>
    /// </summary>
    internal static bool ADeviceHasArrived(IReadOnlySet<uint> devicesLastSeen, uint currentDefault)
        => devicesLastSeen.Count > 0 && currentDefault != 0 && !devicesLastSeen.Contains(currentDefault);

    // The same question against the live machine, compared against the line-up as it was when the hold was
    // taken. Frozen at that moment rather than refreshed on every ask, and that is the point: a device is
    // enumerable a little before the machine defaults to it, so a set refreshed in that window would have
    // already counted the newcomer as familiar by the time the default moved onto it — and the one check
    // that mattered would be the one that found nothing.
    private bool TryFindArrivedDevice(out uint deviceId)
        => TryGetDefaultOutputDevice(out deviceId) && ADeviceHasArrived(DevicesWhenHeldTaken, deviceId);

    private IReadOnlySet<uint> DevicesWhenHeldTaken
    {
        get
        {
            lock (_deviceListLock)
            {
                return _devicesWhenHeldTaken;
            }
        }
    }

    // What the machine had when we took the device, and nothing once we have given it back: an empty set
    // is no information, which is what a question asked without a hold behind it deserves.
    private void RememberTheLineUp(bool holding)
    {
        var devices = holding ? ReadDeviceIds() : [];
        lock (_deviceListLock)
        {
            _devicesWhenHeldTaken = devices;
        }
    }

    // Every audio object the machine has, output and input alike. Not filtered to outputs: the only thing
    // asked of this set is whether the default output is in it, and the default output is always one of
    // these — filtering would cost a stream-configuration read per device to change no answer.
    private static HashSet<uint> ReadDeviceIds()
    {
        var buffer = IntPtr.Zero;
        try
        {
            var address = Address(Devices);
            if (AudioObjectGetPropertyDataSize(SystemObject, ref address, 0, IntPtr.Zero, out var size) != 0
                || size == 0)
            {
                return [];
            }

            buffer = Marshal.AllocHGlobal((int)size);
            if (AudioObjectGetPropertyData(SystemObject, ref address, 0, IntPtr.Zero, ref size, buffer) != 0)
            {
                return [];
            }

            var ids = new HashSet<uint>();
            for (var offset = 0; offset + sizeof(uint) <= size; offset += sizeof(uint))
            {
                ids.Add((uint)Marshal.ReadInt32(buffer, offset));
            }

            return ids;
        }
        finally
        {
            if (buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    // The stream carrying the device's output. The first one: an ordinary output device has exactly one,
    // and the formats of an aggregate's several are not one question with one answer — which is a device
    // this mode has nothing useful to say about anyway.
    private bool TryGetOutputStream(out uint streamId)
    {
        streamId = 0;
        if (!_device.TryGetTarget(out var deviceId))
        {
            return false;
        }

        var buffer = IntPtr.Zero;
        try
        {
            var address = Address(Streams, ScopeOutput, ElementMain);
            if (AudioObjectGetPropertyDataSize(deviceId, ref address, 0, IntPtr.Zero, out var size) != 0
                || size < sizeof(uint))
            {
                return false;
            }

            buffer = Marshal.AllocHGlobal((int)size);
            if (AudioObjectGetPropertyData(deviceId, ref address, 0, IntPtr.Zero, ref size, buffer) != 0)
            {
                return false;
            }

            streamId = (uint)Marshal.ReadInt32(buffer, 0);
            return streamId != 0;
        }
        finally
        {
            if (buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    private static bool TryReadPhysicalFormat(uint streamId, out AudioStreamBasicDescription format)
    {
        var address = Address(PhysicalFormat);
        var size = (uint)Marshal.SizeOf<AudioStreamBasicDescription>();
        return AudioObjectGetPropertyData(streamId, ref address, 0, IntPtr.Zero, ref size, out format) == 0;
    }

    // Every format the stream offers, each with the span of rates it offers it at. Empty on any failure,
    // which the chooser reads as "nothing usable" and answers by leaving the device alone.
    private static IReadOnlyList<AudioStreamRangedDescription> ReadAvailablePhysicalFormats(uint streamId)
    {
        var buffer = IntPtr.Zero;
        try
        {
            var address = Address(AvailablePhysicalFormats);
            if (AudioObjectGetPropertyDataSize(streamId, ref address, 0, IntPtr.Zero, out var size) != 0
                || size == 0)
            {
                return [];
            }

            buffer = Marshal.AllocHGlobal((int)size);
            if (AudioObjectGetPropertyData(streamId, ref address, 0, IntPtr.Zero, ref size, buffer) != 0)
            {
                return [];
            }

            var stride = Marshal.SizeOf<AudioStreamRangedDescription>();
            var formats = new List<AudioStreamRangedDescription>();
            for (var offset = 0; offset + stride <= size; offset += stride)
            {
                formats.Add(Marshal.PtrToStructure<AudioStreamRangedDescription>(buffer + offset));
            }

            return formats;
        }
        finally
        {
            if (buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    // Which process holds the device, or -1 for nobody. Any failure reads as "nobody", because a device we
    // cannot ask about is one the attempt below will be refused by anyway.
    private static int ReadHogOwner(uint deviceId)
    {
        var address = Address(HogMode);
        var size = (uint)sizeof(int);
        return AudioObjectGetPropertyData(deviceId, ref address, 0, IntPtr.Zero, ref size, out int owner) == 0
            ? owner
            : -1;
    }

    public void RestoreOriginalRate()
    {
        // The width first, deliberately. Writing a physical format writes a rate along with it — the one
        // the device was on when that format was read, which by then was already a rate of ours — so the
        // rate restore below has to come second and have the last word.
        RestoreOriginalFormat();

        int original;
        lock (_restoreLock)
        {
            original = _rateBeforeAurena;
            _rateBeforeAurena = 0;
        }

        if (original <= 0 || CurrentSampleRate() == original)
        {
            return;
        }

        _logger.LogInformation("CoreAudio: restoring the output device to {Rate} Hz", original);
        TrySetSampleRate(original);

        // TrySetSampleRate re-arms the restore point with the rate it just moved away from; that would make
        // a second restore put the device back where Aurena had it.
        lock (_restoreLock)
        {
            _rateBeforeAurena = 0;
        }
    }

    // Put the stream back in the format it was carrying, and forget it. Best-effort and once only, like
    // the rate: a format we cannot write back is a device that has gone away or been taken, and neither is
    // worth retrying at the point this runs.
    private void RestoreOriginalFormat()
    {
        AudioStreamBasicDescription original;
        lock (_restoreLock)
        {
            if (_formatBeforeAurena is not { } remembered)
            {
                return;
            }

            original = remembered;
            _formatBeforeAurena = null;
        }

        try
        {
            if (!TryGetOutputStream(out var streamId))
            {
                return;
            }

            _logger.LogInformation("CoreAudio: restoring the output stream to {Bits}-bit at {Rate} Hz",
                original.BitsPerChannel, (int)original.SampleRate);

            var address = Address(PhysicalFormat);
            AudioObjectSetPropertyData(
                streamId, ref address, 0, IntPtr.Zero,
                (uint)Marshal.SizeOf<AudioStreamBasicDescription>(), ref original);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio: could not restore the output stream's physical format");
        }
    }

    private void RememberFormatBeforeAurena(AudioStreamBasicDescription current)
    {
        lock (_restoreLock)
        {
            _formatBeforeAurena ??= current;
        }
    }

    private void RememberRateBeforeAurena(int current)
    {
        lock (_restoreLock)
        {
            if (_rateBeforeAurena == 0 && current > 0)
            {
                _rateBeforeAurena = current;
            }
        }
    }

    private static bool WaitForWidth(uint streamId, int bitsPerChannel)
    {
        var deadline = DateTime.UtcNow + SettleTimeout;
        while (DateTime.UtcNow < deadline)
        {
            if (TryReadPhysicalFormat(streamId, out var format) && format.BitsPerChannel == bitsPerChannel)
            {
                return true;
            }

            Thread.Sleep(20);
        }

        return false;
    }

    private bool WaitForRate(int sampleRate)
    {
        var deadline = DateTime.UtcNow + SettleTimeout;
        while (DateTime.UtcNow < deadline)
        {
            if (CurrentSampleRate() == sampleRate)
            {
                return true;
            }

            Thread.Sleep(20);
        }

        return false;
    }

    public void Dispose()
    {
        lock (_listenerLock)
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            Unwatch(SystemObject, DefaultOutputDevice);
            if (_listeningDevice != 0)
            {
                Unwatch(_listeningDevice, NominalSampleRate);
                _listeningDevice = 0;
            }
        }
    }

    // CoreAudio calling in. Runs on one of its own threads and must never throw: an exception unwinding from
    // here goes into a native frame. The work is deliberately nothing but a notification — whoever is
    // listening decides what to do with it, on their own thread.
    private int OnPropertyChanged(uint objectId, uint addressCount, IntPtr addresses, IntPtr clientData)
    {
        try
        {
            // The default device changing means the rate we care about now belongs to a different object.
            if (objectId == SystemObject)
            {
                WatchCurrentDevice();
            }

            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio: a device-property notification could not be handled");
        }

        return 0; // noErr — the status is ignored for listeners, but the signature demands one.
    }

    // Point the rate listener at whichever device is default now, moving it off the previous one. A device
    // that has gone away takes its listener with it, so removing from it is allowed to fail quietly.
    private void WatchCurrentDevice()
    {
        TryGetDefaultOutputDevice(out var deviceId);

        lock (_listenerLock)
        {
            if (_isDisposed || deviceId == _listeningDevice)
            {
                return;
            }

            if (_listeningDevice != 0)
            {
                Unwatch(_listeningDevice, NominalSampleRate);
            }

            _listeningDevice = deviceId;
            if (deviceId != 0)
            {
                Watch(deviceId, NominalSampleRate);
            }
        }
    }

    private void Watch(uint objectId, uint selector)
    {
        var address = Address(selector);
        var status = AudioObjectAddPropertyListener(objectId, ref address, _listener, IntPtr.Zero);
        if (status != 0)
        {
            // Not fatal: without the listener the rate is still re-read on each track change, so the
            // readout goes stale between tracks rather than being wrong forever.
            _logger.LogDebug("CoreAudio: could not listen for property {Selector:X} (status {Status})",
                selector, status);
        }
    }

    private void Unwatch(uint objectId, uint selector)
    {
        var address = Address(selector);
        AudioObjectRemovePropertyListener(objectId, ref address, _listener, IntPtr.Zero);
    }
}
