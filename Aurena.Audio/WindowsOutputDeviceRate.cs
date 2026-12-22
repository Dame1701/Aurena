// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Aurena.Audio.Native;
using Aurena.Core;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio;

// Reads the default playback endpoint's shared-mode mix format from WASAPI.
//
// That rate is the Windows equivalent of the macOS nominal rate, and it matters for the same reason: unless
// a program takes the device exclusively, the audio engine resamples everything into the mix format before
// the hardware hears it. So a 96 kHz stream sent to an endpoint mixing at 48 kHz is converted by Windows on
// the way out, whatever the rest of the chain says — the readout is only honest if it can say so.
//
// Every failure path reports 0 ("unknown"), never an exception: this feeds a readout and a rate policy that
// both already handle not knowing, and neither is worth taking playback down for.
[SupportedOSPlatform("windows")]
internal sealed class WindowsOutputDeviceRate(ILogger<WindowsOutputDeviceRate> logger) : IOutputDeviceRate
{
    // Nothing to write: the shared mix format is a user setting in Windows' own Sound panel and no API
    // changes it. The rate is reached instead by opening the endpoint exclusively at it — see
    // RateControl and WindowsAudioSinkFactory — so this stays false rather than pretending otherwise.
    public bool TrySetSampleRate(int sampleRate) => false;

    // The width goes the same way as the rate and for the same reason: shared mode carries the endpoint's
    // mix format, and an exclusive open names the format it wants rather than writing one onto the device.
    // Reporting 0 keeps the readout from claiming a width nobody here measured.
    public int CurrentSampleWidth() => 0;

    public bool TrySetSampleWidth(int significantBits) => false;

    // WASAPI exclusive mode is an open, not a property: WindowsAudioSinkFactory does it by building a
    // wasapisink with exclusive=true, so there is nothing for this route to take.
    public bool TryTakeExclusiveUse() => false;

    public void ReleaseExclusiveUse()
    {
    }

    // Empty, so the picker offers the common hardware rates instead. WASAPI has no "list your rates" call —
    // only IsFormatSupported, one candidate at a time, against an exclusive-mode client we would have to
    // build and tear down purely to ask. A rate the endpoint will not take is answered honestly when it is
    // opened: the exclusive sink fails, playback falls back to shared, and the read-out says so.
    public IReadOnlyList<int> SupportedSampleRates() => [];

    // Never moves the device, so it has nothing to put back.
    public void RestoreOriginalRate()
    {
    }

    // WASAPI can notify through IMMNotificationClient, but that means implementing a COM object to be
    // called back on, which the hand-rolled vtable approach here does not stretch to. Until then the rate is
    // re-read at the moments the caller already re-reads it.
    public event Action? Changed
    {
        add { }
        remove { }
    }

    public AudioDeviceRateControl RateControl => AudioDeviceRateControl.RequiresExclusiveOutput;

    public int CurrentSampleRate() => WithDefaultEndpoint(ReadMixFormatRate, 0);

    // Which endpoint that rate belongs to. The WASAPI endpoint id string, which — unlike the CoreAudio
    // object id the macOS reader hands back — is stable across reboots and replugs; it is still only ever
    // compared with the last one read, never shown.
    //
    // There is no notification behind it (see Changed), so a default endpoint that moves is noticed at the
    // moments the caller already asks: the next track, or the next settings change. That is late, but it is
    // the difference between audio finding its way to the monitor you just plugged in and it staying on the
    // laptop speakers until Aurena is restarted.
    public string? CurrentDeviceId() => WithDefaultEndpoint(ReadEndpointId, null);

    // Both readings are the same errand — get COM up, find the default playback endpoint, ask it one
    // question, put everything back in the reverse order it was taken. Only the question differs, so only
    // the question is passed in; <paramref name="unknown"/> is what a caller gets when any step fails,
    // which is an ordinary answer here rather than an exceptional one.
    private T WithDefaultEndpoint<T>(Func<IntPtr, T> ask, T unknown)
    {
        var initialised = Wasapi.CoInitializeEx(IntPtr.Zero, Wasapi.CoInitMultithreaded);

        // S_FALSE and RPC_E_CHANGED_MODE both mean COM is already up on this thread — fine to use, but not
        // ours to tear down. Only a clean S_OK pairs with a CoUninitialize.
        var weInitialised = initialised == 0;
        if (initialised < 0 && initialised != Wasapi.RpcChangedMode)
        {
            logger.LogDebug("WASAPI: COM could not be initialised on this thread (0x{Result:X8})", initialised);
            return unknown;
        }

        var enumerator = IntPtr.Zero;
        var device = IntPtr.Zero;

        try
        {
            var enumeratorClassId = Wasapi.ClsidMmDeviceEnumerator;
            var enumeratorInterfaceId = Wasapi.IidMmDeviceEnumerator;
            var result = Wasapi.CoCreateInstance(
                ref enumeratorClassId, IntPtr.Zero, Wasapi.ClsCtxAll,
                ref enumeratorInterfaceId, out enumerator);
            if (result < 0 || enumerator == IntPtr.Zero)
            {
                return Unknown("the device enumerator could not be created", result, unknown);
            }

            result = Wasapi.Method<Wasapi.GetDefaultAudioEndpointDelegate>(
                    enumerator, Wasapi.GetDefaultAudioEndpointSlot)
                (enumerator, Wasapi.DataFlowRender, Wasapi.RoleConsole, out device);
            if (result < 0 || device == IntPtr.Zero)
            {
                // No playback endpoint at all is an ordinary state on a headless or freshly-unplugged box.
                return Unknown("there is no default playback endpoint", result, unknown);
            }

            return ask(device);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "WASAPI: the default playback endpoint could not be read");
            return unknown;
        }
        finally
        {
            Wasapi.Release(device);
            Wasapi.Release(enumerator);

            if (weInitialised)
            {
                Wasapi.CoUninitialize();
            }
        }
    }

    private int ReadMixFormatRate(IntPtr device)
    {
        var audioClient = IntPtr.Zero;
        var mixFormat = IntPtr.Zero;
        try
        {
            var audioClientInterfaceId = Wasapi.IidAudioClient;
            var result = Wasapi.Method<Wasapi.ActivateDelegate>(device, Wasapi.ActivateSlot)
                (device, ref audioClientInterfaceId, Wasapi.ClsCtxAll, IntPtr.Zero, out audioClient);
            if (result < 0 || audioClient == IntPtr.Zero)
            {
                return Unknown("the endpoint would not activate an audio client", result, 0);
            }

            result = Wasapi.Method<Wasapi.GetMixFormatDelegate>(audioClient, Wasapi.GetMixFormatSlot)
                (audioClient, out mixFormat);
            if (result < 0 || mixFormat == IntPtr.Zero)
            {
                return Unknown("the mix format could not be read", result, 0);
            }

            var rate = Marshal.ReadInt32(mixFormat, Wasapi.MixFormatSampleRateOffset);

            // A device mid-change can report nonsense; anything outside the range real hardware runs at is
            // treated as not knowing rather than passed on as a rate.
            return rate is > 1000 and < 800000 ? rate : 0;
        }
        finally
        {
            // GetMixFormat allocates with CoTaskMemAlloc and hands ownership over; the audio client is an
            // ordinary COM reference. Released in reverse order of acquisition.
            if (mixFormat != IntPtr.Zero)
            {
                Wasapi.CoTaskMemFree(mixFormat);
            }

            Wasapi.Release(audioClient);
        }
    }

    private string? ReadEndpointId(IntPtr device)
    {
        var id = IntPtr.Zero;
        try
        {
            var result = Wasapi.Method<Wasapi.GetIdDelegate>(device, Wasapi.GetIdSlot)(device, out id);
            if (result < 0 || id == IntPtr.Zero)
            {
                return Unknown("the endpoint would not give up its id", result, (string?)null);
            }

            return Marshal.PtrToStringUni(id);
        }
        finally
        {
            // GetId allocates the string with CoTaskMemAlloc and hands ownership over.
            if (id != IntPtr.Zero)
            {
                Wasapi.CoTaskMemFree(id);
            }
        }
    }

    private T Unknown<T>(string because, int result, T unknown)
    {
        logger.LogDebug("WASAPI: {Because} (0x{Result:X8})", because, result);
        return unknown;
    }
}
