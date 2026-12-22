// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio;

namespace Aurena.Tests.Audio;

// The Linux device-rate query reads what pactl prints, and the parsing is the half of it that can be got
// wrong on a machine that has no sound server at all. These pin it against the real shapes of that output —
// PulseAudio's and PipeWire's pulse layer print the same fields — including the answers that must come back
// as "unknown" rather than as a rate.
public sealed class PulseAudioOutputTests
{
    private const string PactlInfo = """
                                     Server String: /run/user/1000/pulse/native
                                     Library Protocol Version: 35
                                     Server Name: PulseAudio (on PipeWire 1.0.5)
                                     Default Sink: alsa_output.pci-0000_00_1f.3.analog-stereo
                                     Default Source: alsa_input.pci-0000_00_1f.3.analog-stereo
                                     Default Sample Specification: float32le 2ch 48000Hz
                                     Default Channel Map: front-left,front-right
                                     """;

    private const string PactlSinks =
        "0\talsa_output.pci-0000_00_1f.3.analog-stereo\tPipeWire\ts32le 2ch 96000Hz\tRUNNING\n"
        + "1\talsa_output.usb-Topping_D10s\tPipeWire\ts32le 2ch 192000Hz\tSUSPENDED\n";

    [Fact]
    public void TheDefaultSinksOwnRate_IsPreferredOverTheServerDefault()
    {
        // The server's default says 48 kHz while the sink it feeds is running at 96. The sink is the thing
        // the hardware is attached to, so it wins.
        var sink = PulseAudioOutput.ParseDefaultSink(PactlInfo);

        Assert.Equal("alsa_output.pci-0000_00_1f.3.analog-stereo", sink);
        Assert.Equal(96000, PulseAudioOutput.ParseSinkRate(PactlSinks, sink));
    }

    [Fact]
    public void ASinkThatIsNoLongerListed_FallsBackToTheServerDefault()
    {
        // The default sink can disappear between the two commands — a USB DAC unplugged mid-query. The
        // server's own default is a worse answer than the sink's, and a better one than none.
        Assert.Equal(0, PulseAudioOutput.ParseSinkRate(PactlSinks, "alsa_output.that-went-away"));
        Assert.Equal(48000, PulseAudioOutput.ParseDefaultSpecificationRate(PactlInfo));
    }

    [Fact]
    public void OutputFromSomethingThatIsNotPactl_ClaimsNothing()
    {
        // A box with no pactl, a permission error, a translated build — anything unrecognised must read as
        // "unknown", never as a rate nothing measured.
        Assert.Null(PulseAudioOutput.ParseDefaultSink("pactl: command not found"));
        Assert.Equal(0, PulseAudioOutput.ParseDefaultSpecificationRate(string.Empty));
        Assert.Equal(0, PulseAudioOutput.ParseSinkRate(string.Empty, "anything"));
        Assert.Equal(0, PulseAudioOutput.ParseSinkRate(PactlSinks, null));
    }

    [Fact]
    public void ARateNoHardwareRuns_IsTreatedAsUnknown()
    {
        // A server mid-change can print a nonsense specification; passing it on would pin the output to it.
        const string nonsense = "Default Sample Specification: float32le 2ch 0Hz";

        Assert.Equal(0, PulseAudioOutput.ParseDefaultSpecificationRate(nonsense));
        Assert.Equal(0, PulseAudioOutput.ParseSinkRate("0\tsink\tPipeWire\ts16le 2ch 12Hz\tIDLE\n", "sink"));
    }

    // ── Which card is behind the default sink ─────────────────────────────────

    private const string PactlFullListing = """
                                            Sink #0
                                            	State: SUSPENDED
                                            	Name: alsa_output.pci-0000_00_1f.3.analog-stereo
                                            	Description: Built-in Audio
                                            	Properties:
                                            		alsa.card = "1"
                                            		alsa.device = "0"
                                            Sink #1
                                            	State: RUNNING
                                            	Name: alsa_output.usb-Topping_D10s
                                            	Description: Topping D10s
                                            	Properties:
                                            		alsa.card = "2"
                                            		alsa.device = "0"
                                            """;

    [Fact]
    public void TheDefaultSinksCard_IsReadFromItsOwnBlock()
    {
        // Every sink block carries an alsa.card, so taking the first match would open whichever card
        // happened to be listed first — playing to the wrong device entirely.
        Assert.Equal("hw:2,0",
            PulseAudioOutput.ParseSinkAlsaDevice(PactlFullListing, "alsa_output.usb-Topping_D10s"));
        Assert.Equal("hw:1,0",
            PulseAudioOutput.ParseSinkAlsaDevice(PactlFullListing, "alsa_output.pci-0000_00_1f.3.analog-stereo"));
    }

    [Fact]
    public void ASinkThatIsNotAlsaBacked_HasNoDeviceToOpen()
    {
        // A null sink, a network sink, a sink whose card cannot be told. There is nothing safe to open
        // directly, and guessing at hw:0,0 would play to some other card.
        const string notAlsa = """
                               Sink #0
                               	Name: null-sink
                               	Properties:
                               		device.class = "abstract"
                               """;

        Assert.Null(PulseAudioOutput.ParseSinkAlsaDevice(notAlsa, "null-sink"));
        Assert.Null(PulseAudioOutput.ParseSinkAlsaDevice(PactlFullListing, "alsa_output.that-went-away"));
        Assert.Null(PulseAudioOutput.ParseSinkAlsaDevice(PactlFullListing, null));
        Assert.Null(PulseAudioOutput.ParseSinkAlsaDevice(string.Empty, "anything"));
    }
}
