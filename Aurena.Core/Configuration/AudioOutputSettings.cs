// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Core.Configuration;

/// <summary>
///     What rate the audio output runs at.
///     <para>
///         One setting rather than the three this replaced (a mode, a rate, and a switch for whether the
///         hardware was told). Those were three answers to one question — what rate should the device be
///         running at — and they overlapped: pinning to a typed rate and pinning to the device's rate are the
///         same operation with the number from a different place.
///     </para>
///     <para>
///         Every value here describes the device, which is what makes it one list. The default changes
///         nothing about the machine; anything else is the user asking for the machine to change, and is
///         warned about as such.
///     </para>
/// </summary>
public class AudioOutputSettings
{
    public const string SectionName = "AudioOutput";

    /// <summary>
    ///     Bit-perfect output: each file reaches the hardware as it is stored — its own rate, its own sample
    ///     width, its own channels — with nothing left in the chain that could alter a sample.
    ///     <para>
    ///         The device is re-clocked to each file's rate, which is the only arrangement where nothing
    ///         resamples anywhere. It also switches off everything that works by changing samples: the
    ///         equaliser, crossfading, loudness normalisation and the volume fader all leave the chain,
    ///         because a mode that quietly kept any of them would be making a claim it does not keep.
    ///     </para>
    ///     <para>
    ///         This was "switch device rate per track", and deliberately keeps its stored value. Somebody
    ///         who chose that wanted their files to reach the hardware unresampled, which is this with the
    ///         rest of the promise kept — so the rate behaviour they picked survives the upgrade exactly.
    ///         What they also get is their equaliser bypassed, which the editor states plainly rather than
    ///         leaving them to notice.
    ///     </para>
    /// </summary>
    public const int BitPerfect = -1;

    /// <summary>
    ///     The output follows whatever the device is set to, and never changes it. The default, because it
    ///     is the only value that leaves a machine-wide setting alone, and because a device already running
    ///     at the rate its owner chose needs no opinion from a music player.
    /// </summary>
    public const int FollowDevice = 0;

    /// <summary>
    ///     The rates offered when the device cannot list its own — every platform but macOS today. The
    ///     common hardware rates and nothing else: a rate no sound card runs at is not a rate to offer for
    ///     a setting that describes the sound card.
    /// </summary>
    public static readonly IReadOnlyList<int> StandardSampleRates = [44100, 48000, 88200, 96000, 176400, 192000];

    /// <summary>
    ///     The filter quality every resampler in the chain runs at — audioresample's maximum.
    ///     <para>
    ///         Not a setting, because there is nothing to weigh. Measured on the machine this was written
    ///         on, the top quality resamples at 95x realtime against 357x for GStreamer's own default: about
    ///         1% of one core, and some 28 CPU-seconds more per hour of playback, for a difference no
    ///         recording is clean enough to reveal. Asking the user to trade something inaudible against
    ///         something unnoticeable is a worse control than no control.
    ///     </para>
    ///     <para>
    ///         The case that could change this is hardware far weaker than a desktop — a Pi-class kiosk,
    ///         where 95x becomes single digits and shares a core with decode, the equaliser and the UI. That
    ///         would be a decision made from the platform, not one put to the listener.
    ///     </para>
    /// </summary>
    public const int ResamplerQuality = 10;

    /// <summary>
    ///     <see cref="FollowDevice" />, <see cref="BitPerfect" />, or a rate in Hz to put the device on and
    ///     convert everything into.
    /// </summary>
    public int OutputRate { get; set; } = FollowDevice;

    public bool IsBitPerfect => OutputRate == BitPerfect;

    public bool FollowsDevice => OutputRate == FollowDevice;

    /// <summary>
    ///     Whether the device should be moved to the rate being sent. True for everything except the
    ///     default: asking for a rate is asking the hardware to run at it, and following the playing file
    ///     means asking that of each track in turn.
    /// </summary>
    public bool DrivesDeviceRate => OutputRate != FollowDevice;

    /// <summary>
    ///     Whether Aurena should take the output device exclusively, so that nothing else on the machine
    ///     can play while it holds it.
    ///     <para>
    ///         Only <see cref="BitPerfect" /> asks for this, and it is what turns "Aurena does not alter
    ///         these samples" into "nothing alters these samples". Shared output leaves three things
    ///         outside Aurena's view that can: the system volume, anything else making a sound, and a
    ///         device format narrower than the file. None of the three can be detected from inside this
    ///         process, so without exclusive use the stronger claim is not available to make — which is
    ///         why this is a second answer rather than something bit-perfect assumes.
    ///     </para>
    ///     <para>
    ///         Where a rate can only be reached by taking the device
    ///         (<see cref="AudioDeviceRateControl.RequiresExclusiveOutput" /> — Windows and Linux) this is
    ///         not a choice but the mechanism, and the editor forces it on and says why. Where the rate is
    ///         a property write (<see cref="AudioDeviceRateControl.SetsRateDirectly" /> — macOS) it is a
    ///         real decision with a real cost, and is the user's to make.
    ///     </para>
    /// </summary>
    public bool TakesExclusiveControl { get; set; }

    /// <summary>
    ///     The rate to pin the output to, or 0 to leave it carrying whatever the playing file is in.
    ///     Following the device with no device to ask leaves it unpinned, which is no worse than the
    ///     platform could manage anyway.
    /// </summary>
    public int PinnedOutputRate(int deviceSampleRate)
        => OutputRate switch
        {
            BitPerfect => 0,
            FollowDevice => deviceSampleRate > 0 ? deviceSampleRate : 0,
            _ => OutputRate
        };

    /// <summary>What the device is fed, given the rate the bus is carrying.</summary>
    public PcmFormat ResolveOutputFormat(int busSampleRate, int deviceSampleRate = 0)
        => PcmFormat.StereoFloat(PinnedOutputRate(deviceSampleRate) is var pinned and > 0 ? pinned : busSampleRate);

    /// <summary>The startup output format — nothing is playing yet, so an unpinned output starts at the default.</summary>
    public PcmFormat StartupOutputFormat(int deviceSampleRate = 0)
        => ResolveOutputFormat(PcmFormat.DefaultSampleRate, deviceSampleRate);

    /// <summary>
    ///     The rates the picker offers: the device's own where it can say, the common hardware rates where
    ///     it cannot. <see cref="BitPerfect" /> is not in here — it is not a rate, and the UI offers it as
    ///     its own control rather than as an entry in the list.
    /// </summary>
    public static IReadOnlyList<int> SelectableRates(IReadOnlyList<int> deviceRates)
        => deviceRates.Count > 0 ? deviceRates : StandardSampleRates;

    /// <summary>
    ///     The rate in <paramref name="supported" /> closest to <paramref name="wanted" />, or
    ///     <paramref name="wanted" /> unchanged when there is no list to choose from. Used when the offered
    ///     list changes underneath a stored choice — a device swapped for one with different rates.
    /// </summary>
    public static int NearestSupportedRate(int wanted, IReadOnlyList<int> supported)
    {
        if (supported.Count == 0 || wanted <= 0)
        {
            return wanted;
        }

        var nearest = supported[0];
        foreach (var rate in supported)
        {
            if (Math.Abs(rate - wanted) < Math.Abs(nearest - wanted))
            {
                nearest = rate;
            }
        }

        return nearest;
    }

    public void Apply(int outputRate, bool takesExclusiveControl)
    {
        OutputRate = outputRate;
        TakesExclusiveControl = takesExclusiveControl;
    }
}
