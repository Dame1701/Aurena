// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Aurena.Core;
using Aurena.Core.Configuration;
using Microsoft.Extensions.Logging;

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
    private readonly PropertyListener _listener;
    private readonly Lock _listenerLock = new();

    private readonly Lock _restoreLock = new();

    // The device we are currently listening to, so its listener can be moved when the default device changes.
    private uint _listeningDevice;
    private bool _isDisposed;

    public MacOutputDeviceRate(ILogger<MacOutputDeviceRate> logger)
    {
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

    // The device this process holds under hog mode, or 0 for none. Held under _restoreLock with the rate
    // to put back, because both are machine-wide state Aurena has to give up in the same breath.
    private uint _hoggedDevice;
    private const string CoreAudio = "/System/Library/Frameworks/CoreAudio.framework/CoreAudio";

    // CoreAudio's four-character selector codes, as the header spells them.
    private const uint SystemObject = 1; // kAudioObjectSystemObject
    private const uint DefaultOutputDevice = 0x644F7574; // 'dOut'
    private const uint NominalSampleRate = 0x6E737274; // 'nsrt'
    private const uint AvailableNominalSampleRates = 0x6E737223; // 'nsr#'
    private const uint HogMode = 0x6F696E6B; // 'oink'
    private const uint ScopeGlobal = 0x676C6F62; // 'glob'
    private const uint ElementMain = 0;

    public AudioDeviceRateControl RateControl => AudioDeviceRateControl.SetsRateDirectly;

    public int CurrentSampleRate()
    {
        try
        {
            if (!TryGetDefaultOutputDevice(out var deviceId))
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
        => TryGetDefaultOutputDevice(out var deviceId) ? deviceId.ToString() : null;

    // The rates the hardware actually offers — the list Audio MIDI Setup shows. Reported as ranges, almost
    // always one degenerate range per rate; see CoreAudioRates.
    public IReadOnlyList<int> SupportedSampleRates()
    {
        var buffer = IntPtr.Zero;
        try
        {
            if (!TryGetDefaultOutputDevice(out var deviceId))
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

            if (!TryGetDefaultOutputDevice(out var deviceId))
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
    ///     Take CoreAudio's hog mode on the default output device, which is macOS's sole-use flag: the
    ///     device answers only this process until it is given back.
    ///     <para>
    ///         It is what makes bit-perfect a fact rather than a likelihood here. Matching the device's
    ///         nominal rate stops it resampling, but the HAL still mixes: the system volume, a notification
    ///         sound and anything else playing all reach the hardware through the same summing stage, and
    ///         none of that is visible from inside this process. Holding the device is what removes them.
    ///     </para>
    ///     <para>
    ///         Not the whole of the claim: the device's <i>physical</i> format — its width — is a separate
    ///         property this does not yet set, so a device configured narrower than the file still narrows
    ///         it. See the note on the mode in AudioOutputSettings.
    ///     </para>
    /// </summary>
    public bool TryTakeExclusiveUse()
    {
        try
        {
            if (!TryGetDefaultOutputDevice(out var deviceId))
            {
                return false;
            }

            var holder = ReadHogOwner(deviceId);
            var ours = Environment.ProcessId;
            if (holder == ours)
            {
                return true; // already ours, and asking again would be a second claim to release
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

            lock (_restoreLock)
            {
                _hoggedDevice = deviceId;
            }

            _logger.LogInformation("CoreAudio: holding the output device exclusively");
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
        uint held;
        lock (_restoreLock)
        {
            held = _hoggedDevice;
            _hoggedDevice = 0;
        }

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

    private static bool TryGetDefaultOutputDevice(out uint deviceId)
    {
        var address = Address(DefaultOutputDevice);
        var size = (uint)sizeof(uint);
        return AudioObjectGetPropertyData(SystemObject, ref address, 0, IntPtr.Zero, ref size, out deviceId) == 0
               && deviceId != 0;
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

    private static AudioObjectPropertyAddress Address(uint selector)
        => new()
        {
            Selector = selector,
            Scope = ScopeGlobal,
            Element = ElementMain
        };

    // Two declarations of the one C function rather than a pointer: the out parameter is blittable, so the
    // marshaller passes its address, which is exactly what CoreAudio's void* wants — and the project stays
    // free of unsafe code for the sake of two reads.
    [DllImport(CoreAudio)]
    private static extern int AudioObjectGetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        ref uint dataSize,
        out uint data);

    [DllImport(CoreAudio, EntryPoint = "AudioObjectGetPropertyData")]
    private static extern int AudioObjectGetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        ref uint dataSize,
        out double data);

    [DllImport(CoreAudio)]
    private static extern int AudioObjectGetPropertyDataSize(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        out uint dataSize);

    [DllImport(CoreAudio, EntryPoint = "AudioObjectGetPropertyData")]
    private static extern int AudioObjectGetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        ref uint dataSize,
        IntPtr data);

    // The listener CoreAudio calls back on. Cdecl, and the addresses argument is left as a raw pointer
    // because nothing here needs to read it — being told something changed is the whole signal.
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int PropertyListener(uint objectId, uint addressCount, IntPtr addresses, IntPtr clientData);

    [DllImport(CoreAudio)]
    private static extern int AudioObjectAddPropertyListener(
        uint objectId, ref AudioObjectPropertyAddress address, PropertyListener listener, IntPtr clientData);

    [DllImport(CoreAudio)]
    private static extern int AudioObjectRemovePropertyListener(
        uint objectId, ref AudioObjectPropertyAddress address, PropertyListener listener, IntPtr clientData);

    [DllImport(CoreAudio)]
    private static extern int AudioObjectSetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        uint dataSize,
        ref double data);

    // Hog mode is a pid_t either way, so it needs a signed pair of its own: -1 means nobody holds the
    // device, which an unsigned read would report as four billion.
    [DllImport(CoreAudio, EntryPoint = "AudioObjectSetPropertyData")]
    private static extern int AudioObjectSetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        uint dataSize,
        ref int data);

    [DllImport(CoreAudio, EntryPoint = "AudioObjectGetPropertyData")]
    private static extern int AudioObjectGetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        ref uint dataSize,
        out int data);

    [StructLayout(LayoutKind.Sequential)]
    private struct AudioObjectPropertyAddress
    {
        public uint Selector;
        public uint Scope;
        public uint Element;
    }
}
