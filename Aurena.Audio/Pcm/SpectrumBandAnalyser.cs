// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Aurena.Core;

namespace Aurena.Audio.Pcm;

/// <summary>
///     The VU meter's band levels, computed from raw PCM in managed code.
///     <para>
///         This replaces the GStreamer <c>spectrum</c> element, and deliberately reproduces its arithmetic
///         rather than improving on it: the meter, its decay and its tests are all calibrated against what
///         that element produced, so a port that changed the numbers would change every user's display
///         while claiming to fix a format problem. What it does add is <i>reach</i> — an element has to
///         negotiate caps, and <c>spectrum</c>'s pad template never listed <c>S24_32LE</c>, so the bars sat
///         still for 24-bit FLAC. Nothing here negotiates anything; every format the PCM bus can carry is
///         just bytes to be read.
///     </para>
///     <para>
///         The arithmetic, matching <c>gstspectrum.c</c>: channels are averaged into one mono signal
///         normalised to ±1; a Hamming-windowed transform of <see cref="WindowLength" /> frames runs once
///         per whole window; each band's power is turned into dB, floored at <see cref="ThresholdDb" />,
///         and averaged over the posting interval. <see cref="Levels" /> is that average mapped onto 0–1.
///     </para>
///     <para>
///         <b>The bands are linear across 0..Nyquist and move with the sample rate</b> — band <c>b</c>
///         covers <c>b × rate / WindowLength</c>. That is not what anyone would design for music (a
///         logarithmic set is), but it is what the element was producing here, because the
///         <c>frequency-scale</c> property the bridge tried to set does not exist on this build and the set
///         was swallowed. Making the bands logarithmic is a deliberate change to every meter, to be taken
///         on its own rather than smuggled in with a port.
///     </para>
///     <para>
///         Not thread-safe, and not meant to be: one instance belongs to one stream, fed from the one
///         thread that carries it.
///     </para>
/// </summary>
internal sealed class SpectrumBandAnalyser
{
    /// <summary>How many bands the meter draws — the same ten the equaliser has.</summary>
    internal const int Bands = 10;

    /// <summary>The floor, in dB, that a band level of 0 corresponds to.</summary>
    internal const double ThresholdDb = -80d;

    /// <summary>
    ///     How much audio each published set of levels covers: ~30 Hz, which is a little under one set per
    ///     displayed frame. Twice this rate was measured to cost two messages per frame, of which only the
    ///     newer was ever drawn.
    /// </summary>
    internal const long IntervalNs = 33_000_000;

    private const long NanosecondsPerSecond = 1_000_000_000;

    // The transform length that yields exactly one bin per band: a real transform of n frames produces
    // n / 2 + 1 bins, so 2 × bands − 2 frames give `bands` of them. It is what the element used, and it is
    // why the bands come out linear and rate-dependent.
    private const int WindowLength = 2 * Bands - 2;

    // The transform is small enough (10 bands × 18 frames) that a direct evaluation costs less than
    // bringing in an FFT that would have to handle a length of 18 anyway — around 400k multiply-adds a
    // second at CD rate, against the tens of millions a decoder is already doing.
    private static readonly double[] Cosines = new double[Bands * WindowLength];
    private static readonly double[] Sines = new double[Bands * WindowLength];
    private static readonly double[] HammingWindow = new double[WindowLength];

    private readonly double[] _accumulatedDb = new double[Bands];
    private readonly byte[] _partialFrame;

    // The last WindowLength frames, oldest at _ringPosition. Kept across intervals, as the element kept
    // its input ring: a window is a window regardless of which interval it is being counted towards.
    private readonly double[] _ring = new double[WindowLength];
    private readonly double[] _windowed = new double[WindowLength];

    // Interval length in frames, and the nanoseconds of it that integer division threw away. Carrying the
    // remainder and spending it as a whole extra frame when it reaches a second keeps the posting rate on
    // 33 ms at rates the interval does not divide — 44.1 kHz among them.
    private readonly long _errorPerInterval;
    private readonly long _framesPerInterval;

    private long _accumulatedError;
    private long _framesThisInterval;
    private long _framesTodo;
    private int _partialLength;
    private int _ringPosition;
    private int _transformCount;

    static SpectrumBandAnalyser()
    {
        // Hamming over `WindowLength`, not the textbook `WindowLength − 1`: that is what gstfft does, and
        // the difference is not academic at a window this short — measured against the element, the wrong
        // denominator moves the two leakage-dominated end bands by 5 dB while leaving the middle eight
        // looking perfect. SpectrumBandAnalyserScaleTests is what caught it and is what would catch it
        // again.
        for (var i = 0; i < WindowLength; i++)
        {
            HammingWindow[i] = 0.53836d - 0.46164d * Math.Cos(2d * Math.PI * i / WindowLength);
        }

        for (var band = 0; band < Bands; band++)
        {
            for (var i = 0; i < WindowLength; i++)
            {
                var angle = 2d * Math.PI * band * i / WindowLength;
                Cosines[band * WindowLength + i] = Math.Cos(angle);
                Sines[band * WindowLength + i] = Math.Sin(angle);
            }
        }
    }

    internal SpectrumBandAnalyser(PcmFormat format)
    {
        if (!format.IsValid)
        {
            throw new ArgumentException($"Cannot analyse a stream of shape {format}.", nameof(format));
        }

        Format = format;
        _partialFrame = new byte[format.BytesPerFrame];
        _framesPerInterval = Math.Max(1, IntervalNs * format.SampleRate / NanosecondsPerSecond);
        _errorPerInterval = IntervalNs * format.SampleRate % NanosecondsPerSecond;
        _framesTodo = _framesPerInterval;
        Levels = ImmutableArray.Create(new float[Bands]);
    }

    /// <summary>The stream shape this analyser reads. A stream that changes shape needs a new one.</summary>
    internal PcmFormat Format { get; }

    /// <summary>
    ///     The most recently completed interval's band levels: ten magnitudes from 0 (at or below the
    ///     <see cref="ThresholdDb" /> floor) to 1 (full scale). Silence until the first interval completes.
    /// </summary>
    internal ImmutableArray<float> Levels { get; private set; }

    /// <summary>
    ///     Reads a run of interleaved PCM, and reports whether it carried the stream past the end of an
    ///     interval — at which point <see cref="Levels" /> holds a fresh set.
    ///     <para>
    ///         A run long enough to complete two intervals leaves only the later one in
    ///         <see cref="Levels" />. That is the same discard the meter would make anyway, drawing at a
    ///         rate no faster than the levels arrive.
    ///     </para>
    /// </summary>
    internal bool Append(ReadOnlySpan<byte> pcm)
    {
        var bytesPerFrame = Format.BytesPerFrame;
        var completed = false;

        // A buffer is not obliged to end on a frame boundary, and one that does not would otherwise shift
        // every channel by a sample for the rest of the stream.
        if (_partialLength > 0)
        {
            var needed = bytesPerFrame - _partialLength;
            if (pcm.Length < needed)
            {
                pcm.CopyTo(_partialFrame.AsSpan(_partialLength));
                _partialLength += pcm.Length;
                return false;
            }

            pcm[..needed].CopyTo(_partialFrame.AsSpan(_partialLength));
            _partialLength = 0;
            completed |= AddFrame(_partialFrame);
            pcm = pcm[needed..];
        }

        var wholeFrames = pcm.Length / bytesPerFrame;
        for (var frame = 0; frame < wholeFrames; frame++)
        {
            completed |= AddFrame(pcm.Slice(frame * bytesPerFrame, bytesPerFrame));
        }

        var remainder = pcm.Length - wholeFrames * bytesPerFrame;
        if (remainder > 0)
        {
            pcm[^remainder..].CopyTo(_partialFrame);
            _partialLength = remainder;
        }

        return completed;
    }

    // One frame: mixed down to mono, added to the window, and counted towards both the next transform and
    // the interval that transform will be averaged into.
    private bool AddFrame(ReadOnlySpan<byte> frame)
    {
        var sum = 0d;
        for (var channel = 0; channel < Format.ChannelCount; channel++)
        {
            sum += ReadSample(frame, channel);
        }

        _ring[_ringPosition] = sum / Format.ChannelCount;
        _ringPosition = (_ringPosition + 1) % WindowLength;
        _framesThisInterval++;

        if (_framesThisInterval % WindowLength == 0)
        {
            Transform();
        }

        if (_framesThisInterval < _framesTodo)
        {
            return false;
        }

        // A rate so low that an interval holds less than one window still reports something, out of the
        // window as it stands, rather than dividing by zero or going silent.
        if (_transformCount == 0)
        {
            Transform();
        }

        PublishInterval();
        return true;
    }

    private void Transform()
    {
        for (var i = 0; i < WindowLength; i++)
        {
            _windowed[i] = _ring[(_ringPosition + i) % WindowLength] * HammingWindow[i];
        }

        for (var band = 0; band < Bands; band++)
        {
            var offset = band * WindowLength;
            var real = 0d;
            var imaginary = 0d;
            for (var i = 0; i < WindowLength; i++)
            {
                real += _windowed[i] * Cosines[offset + i];
                imaginary -= _windowed[i] * Sines[offset + i];
            }

            var power = (real * real + imaginary * imaginary) / ((double)WindowLength * WindowLength);
            var decibels = 10d * Math.Log10(power);

            // Written as a negated greater-than so that silence (log10(0) = −∞) and a NaN that rode in on a
            // corrupt float stream both land on the floor. A `<` comparison lets NaN through, and one NaN
            // in the accumulator would leave the meter dead for the rest of the track.
            _accumulatedDb[band] += decibels > ThresholdDb ? decibels : ThresholdDb;
        }

        _transformCount++;
    }

    private void PublishInterval()
    {
        var levels = new float[Bands];
        for (var band = 0; band < Bands; band++)
        {
            var decibels = _accumulatedDb[band] / _transformCount;
            levels[band] = (float)Math.Clamp((decibels - ThresholdDb) / -ThresholdDb, 0d, 1d);
        }

        // Handed straight to the immutable wrapper rather than copied: this method allocated the array and
        // keeps no reference to it.
        Levels = ImmutableCollectionsMarshal.AsImmutableArray(levels);

        Array.Clear(_accumulatedDb);
        _transformCount = 0;
        _framesThisInterval = 0;

        _accumulatedError += _errorPerInterval;
        if (_accumulatedError >= NanosecondsPerSecond)
        {
            _accumulatedError -= NanosecondsPerSecond;
            _framesTodo = _framesPerInterval + 1;
        }
        else
        {
            _framesTodo = _framesPerInterval;
        }
    }

    // One channel of one frame as ±1. The integer scalings are the element's own: the largest magnitude
    // the depth can hold, so a full-scale square wave reads as 0 dB.
    private double ReadSample(ReadOnlySpan<byte> frame, int channel)
    {
        var offset = channel * Format.BytesPerSample;
        return Format.SampleFormat switch
        {
            PcmSampleFormat.S16Le => BinaryPrimitives.ReadInt16LittleEndian(frame[offset..]) / 32767d,
            PcmSampleFormat.S24Le => ReadInt24(frame[offset..]) / 8388607d,
            // 24 bits carried in four bytes: re-extending the sign from bit 23 costs two shifts and means
            // a container whose top byte is not already sign-fill cannot read as a huge sample.
            PcmSampleFormat.S24_32Le =>
                (BinaryPrimitives.ReadInt32LittleEndian(frame[offset..]) << 8 >> 8) / 8388607d,
            PcmSampleFormat.S32Le => BinaryPrimitives.ReadInt32LittleEndian(frame[offset..]) / 2147483647d,
            PcmSampleFormat.F32Le => BinaryPrimitives.ReadSingleLittleEndian(frame[offset..]),
            PcmSampleFormat.F64Le => BinaryPrimitives.ReadDoubleLittleEndian(frame[offset..]),
            _ => throw new ArgumentOutOfRangeException(
                nameof(frame), Format.SampleFormat, "Unknown PCM sample format")
        };
    }

    private static int ReadInt24(ReadOnlySpan<byte> sample)
    {
        var value = sample[0] | (sample[1] << 8) | (sample[2] << 16);
        return (value << 8) >> 8;
    }
}
