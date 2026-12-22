// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.Versioning;
using Aurena.Core;
using Microsoft.Extensions.Logging;
using static Aurena.Audio.MacCoreAudio;

namespace Aurena.Audio;

// The default output device's own volume, through CoreAudio.
//
// It exists for one situation: bit-perfect output with the device held. Aurena's fader is a multiply, so
// the mode takes it out of the chain, and hog mode locks out the system's slider, System Settings and the
// keyboard keys — leaving no way to change the level without leaving the mode. The process holding the
// device may still write its properties, so this is the way back to a working fader.
//
// Whether writing it keeps the output bit-perfect is the DEVICE's business and CoreAudio will not say. A
// DAC whose volume is a hardware attenuator turns the signal down after conversion and the bits we sent
// arrived as sent; one that implements volume in software does so out of our sight. Aurena therefore
// presents this as the device's own volume rather than as a promise about the samples.
//
// Everything is best-effort. A fixed-output DAC has no volume property at all, some devices have one they
// will not let anyone write, and many have no main-element control but one per channel. Each of those is
// an ordinary answer, not a failure: HasVolumeControl goes false and the fader says why.
[SupportedOSPlatform("macos")]
internal sealed class MacOutputDeviceVolume : IOutputDeviceVolume, IDisposable
{
    private readonly ILogger<MacOutputDeviceVolume> _logger;

    // Kept alive for as long as CoreAudio may call it: a delegate passed native and then collected is a
    // jump into freed memory the next time the level moves.
    private readonly PropertyListener _listener;

    private readonly Lock _listenerLock = new();
    private uint _listeningDevice;
    private bool _isDisposed;

    // What the device was on before Aurena first moved it, and which device that was. Held together under
    // one lock because they are one fact: a level without its device restores onto whatever is default now.
    private readonly Lock _restoreLock = new();
    private float _volumeBeforeAurena = -1f;
    private uint _movedDevice;

    private readonly MacHeldOutputDevice _device;

    public MacOutputDeviceVolume(MacHeldOutputDevice device, ILogger<MacOutputDeviceVolume> logger)
    {
        _device = device;
        _logger = logger;
        _listener = OnPropertyChanged;

        Watch(SystemObject, DefaultOutputDevice);
        WatchCurrentDevice();
    }

    public event Action? VolumeChanged;

    /// <summary>
    ///     Whether the device has a volume this process may write — asked fresh each time, because the
    ///     answer belongs to whichever device is default now and that can change while Aurena runs.
    /// </summary>
    public bool HasVolumeControl
    {
        get
        {
            try
            {
                return _device.TryGetTarget(out var deviceId) && FindWritableElements(deviceId).Count > 0;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "CoreAudio: could not tell whether the device has a volume control");
                return false;
            }
        }
    }

    /// <summary>
    ///     The device's level, 0..1. Where the control is per-channel the loudest channel is reported: a
    ///     device left unbalanced would otherwise read quieter than it sounds, and the fader would jump on
    ///     the first touch.
    /// </summary>
    public float? CurrentVolume()
    {
        try
        {
            if (!_device.TryGetTarget(out var deviceId))
            {
                return null;
            }

            float? loudest = null;
            foreach (var element in FindWritableElements(deviceId))
            {
                if (TryReadVolume(deviceId, element, out var level) && (loudest is null || level > loudest))
                {
                    loudest = level;
                }
            }

            return loudest;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio: could not read the device's volume");
            return null;
        }
    }

    public bool TrySetVolume(float level)
    {
        try
        {
            if (!_device.TryGetTarget(out var deviceId))
            {
                return false;
            }

            var elements = FindWritableElements(deviceId);
            if (elements.Count == 0)
            {
                return false;
            }

            // Before the first write, and only then: what the device was on is the thing we give back, so
            // it must be read before we are the reason it changed.
            RememberVolumeBeforeAurena(deviceId);

            var wanted = Math.Clamp(level, 0f, 1f);
            var wrote = false;
            foreach (var element in elements)
            {
                var address = Address(VolumeScalar, ScopeOutput, element);
                var requested = wanted;
                var status = AudioObjectSetPropertyData(
                    deviceId, ref address, 0, IntPtr.Zero, sizeof(float), ref requested);

                // Every channel is written even if one refuses: a partial write leaves the device
                // unbalanced, which is worse than the level not moving.
                wrote |= status == 0;
                if (status != 0)
                {
                    _logger.LogDebug(
                        "CoreAudio: the device refused a volume write on element {Element} (status {Status})",
                        element, status);
                }
            }

            return wrote;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio: could not set the device's volume");
            return false;
        }
    }

    /// <summary>
    ///     The device's own mute, where it has one. Distinct from a level of zero: a device that is muted
    ///     remembers what it was on, which is exactly what the transport's mute button means.
    /// </summary>
    public bool? CurrentMute()
    {
        try
        {
            if (!_device.TryGetTarget(out var deviceId))
            {
                return null;
            }

            var address = Address(Mute, ScopeOutput, ElementMain);
            if (!AudioObjectHasProperty(deviceId, ref address))
            {
                return null;
            }

            var size = (uint)sizeof(uint);
            var status = AudioObjectGetPropertyData(
                deviceId, ref address, 0, IntPtr.Zero, ref size, out uint muted);

            return status == 0 ? muted != 0 : null;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio: could not read the device's mute");
            return null;
        }
    }

    public bool TrySetMute(bool muted)
    {
        try
        {
            if (!_device.TryGetTarget(out var deviceId))
            {
                return false;
            }

            var address = Address(Mute, ScopeOutput, ElementMain);
            if (!AudioObjectHasProperty(deviceId, ref address)
                || AudioObjectIsPropertySettable(deviceId, ref address, out var settable) != 0
                || !settable)
            {
                return false;
            }

            var requested = muted ? 1u : 0u;
            return AudioObjectSetPropertyData(
                deviceId, ref address, 0, IntPtr.Zero, sizeof(uint), ref requested) == 0;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio: could not set the device's mute");
            return false;
        }
    }

    /// <summary>
    ///     Put the level back where it was found. Addressed by the device we moved rather than whichever is
    ///     default now — the default can move while we hold one, and restoring onto the wrong device would
    ///     both miss the one we changed and change one we never touched.
    /// </summary>
    public void RestoreOriginalVolume()
    {
        float level;
        uint deviceId;
        lock (_restoreLock)
        {
            level = _volumeBeforeAurena;
            deviceId = _movedDevice;
            _volumeBeforeAurena = -1f;
            _movedDevice = 0;
        }

        if (level < 0f || deviceId == 0)
        {
            return; // never moved it, so there is nothing to give back
        }

        try
        {
            foreach (var element in FindWritableElements(deviceId))
            {
                var address = Address(VolumeScalar, ScopeOutput, element);
                var requested = level;
                AudioObjectSetPropertyData(
                    deviceId, ref address, 0, IntPtr.Zero, sizeof(float), ref requested);
            }

            _logger.LogInformation("CoreAudio: put the device's volume back to {Level:P0}", level);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio: could not put the device's volume back");
        }
    }

    /// <summary>
    ///     What the device was on before Aurena first moved it, or null when it has not moved one. Read by
    ///     the coordinator so the level can be persisted and given back after a crash, which an in-memory
    ///     field cannot survive.
    /// </summary>
    public float? VolumeBeforeAurena
    {
        get
        {
            lock (_restoreLock)
            {
                return _volumeBeforeAurena < 0f ? null : _volumeBeforeAurena;
            }
        }
    }

    /// <summary>
    ///     Adopt a level remembered from a previous run as the one to restore, if this run has not already
    ///     moved the device. Lets a session that ended without restoring — a crash, a kill — be put right
    ///     by the next one.
    /// </summary>
    public void AdoptVolumeBeforeAurena(float level)
    {
        if (level < 0f || !_device.TryGetTarget(out var deviceId))
        {
            return;
        }

        lock (_restoreLock)
        {
            if (_volumeBeforeAurena >= 0f)
            {
                return; // this run already read it for itself, which is the better answer
            }

            _volumeBeforeAurena = Math.Clamp(level, 0f, 1f);
            _movedDevice = deviceId;
        }
    }

    private void RememberVolumeBeforeAurena(uint deviceId)
    {
        lock (_restoreLock)
        {
            if (_volumeBeforeAurena >= 0f && _movedDevice == deviceId)
            {
                return;
            }
        }

        // Read outside the lock: CurrentVolume takes the CoreAudio path, and holding a lock across a
        // native call that can block on the device's own state is how a UI freeze starts.
        var current = CurrentVolume();
        if (current is not { } level)
        {
            return;
        }

        lock (_restoreLock)
        {
            if (_volumeBeforeAurena >= 0f && _movedDevice == deviceId)
            {
                return;
            }

            _volumeBeforeAurena = level;
            _movedDevice = deviceId;
        }
    }

    /// <summary>
    ///     Which elements of the device's output scope carry a writable volume: the main element where the
    ///     device has one, otherwise each channel that does.
    ///     <para>
    ///         Both cases are common. A USB DAC usually exposes a main control; an aggregate device or a
    ///         built-in output often exposes only channels 1 and 2. A device with neither is a fixed
    ///         output, and an empty list is how that is reported.
    ///     </para>
    /// </summary>
    private static List<uint> FindWritableElements(uint deviceId)
    {
        var main = Address(VolumeScalar, ScopeOutput, ElementMain);
        if (IsWritable(deviceId, ref main))
        {
            return [ElementMain];
        }

        var channels = new List<uint>();
        for (var channel = 1u; channel <= 2u; channel++)
        {
            var address = Address(VolumeScalar, ScopeOutput, channel);
            if (IsWritable(deviceId, ref address))
            {
                channels.Add(channel);
            }
        }

        return channels;
    }

    // Having the property and being allowed to write it are separate questions, and a device can answer
    // yes to the first and no to the second.
    private static bool IsWritable(uint deviceId, ref AudioObjectPropertyAddress address)
        => AudioObjectHasProperty(deviceId, ref address)
           && AudioObjectIsPropertySettable(deviceId, ref address, out var settable) == 0
           && settable;

    private static bool TryReadVolume(uint deviceId, uint element, out float level)
    {
        var address = Address(VolumeScalar, ScopeOutput, element);
        var size = (uint)sizeof(float);
        var status = AudioObjectGetPropertyData(
            deviceId, ref address, 0, IntPtr.Zero, ref size, out level);
        return status == 0;
    }

    // CoreAudio calling in, on one of its own threads. Must never throw: an exception unwinding from here
    // goes into a native frame. Nothing but a notification — whoever listens decides what to do with it.
    private int OnPropertyChanged(uint objectId, uint addressCount, IntPtr addresses, IntPtr clientData)
    {
        try
        {
            if (objectId == SystemObject)
            {
                WatchCurrentDevice();
            }

            VolumeChanged?.Invoke();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio: a volume notification could not be handled");
        }

        return 0; // noErr — ignored for listeners, but the signature demands one.
    }

    // Follow the default device, listening on whichever one is current. The main element is watched where
    // the device has one and the channels otherwise, mirroring where the value is actually read from.
    private void WatchCurrentDevice()
    {
        _device.TryGetTarget(out var deviceId);

        lock (_listenerLock)
        {
            if (_isDisposed || deviceId == _listeningDevice)
            {
                return;
            }

            if (_listeningDevice != 0)
            {
                UnwatchVolume(_listeningDevice);
            }

            _listeningDevice = deviceId;
            if (deviceId != 0)
            {
                WatchVolume(deviceId);
            }
        }
    }

    private void WatchVolume(uint deviceId)
    {
        foreach (var element in FindWritableElements(deviceId))
        {
            var address = Address(VolumeScalar, ScopeOutput, element);
            var status = AudioObjectAddPropertyListener(deviceId, ref address, _listener, IntPtr.Zero);
            if (status != 0)
            {
                // Not fatal: without the listener a level moved elsewhere is picked up the next time the
                // fader is read rather than the moment it changes.
                _logger.LogDebug("CoreAudio: could not listen for the device's volume (status {Status})", status);
            }
        }
    }

    private void UnwatchVolume(uint deviceId)
    {
        // The device may have gone away, taking its listeners with it, so removal is allowed to fail.
        for (var element = 0u; element <= 2u; element++)
        {
            var address = Address(VolumeScalar, ScopeOutput, element);
            AudioObjectRemovePropertyListener(deviceId, ref address, _listener, IntPtr.Zero);
        }
    }

    private void Watch(uint objectId, uint selector)
    {
        var address = Address(selector);
        var status = AudioObjectAddPropertyListener(objectId, ref address, _listener, IntPtr.Zero);
        if (status != 0)
        {
            _logger.LogDebug("CoreAudio: could not listen for property {Selector:X} (status {Status})",
                selector, status);
        }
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

            var address = Address(DefaultOutputDevice);
            AudioObjectRemovePropertyListener(SystemObject, ref address, _listener, IntPtr.Zero);

            if (_listeningDevice != 0)
            {
                UnwatchVolume(_listeningDevice);
                _listeningDevice = 0;
            }
        }

        // The device's level is machine-wide state with no owner. Putting it back is the same bargain the
        // rate makes: a clean exit restores it, a crash leaves it — which is why it is also persisted.
        RestoreOriginalVolume();
    }
}
