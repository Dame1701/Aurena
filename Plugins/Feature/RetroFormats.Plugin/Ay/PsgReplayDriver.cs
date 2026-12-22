// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using RetroSound.Ayumi;
using RetroSound.Core.Models;
using RetroSound.Core.Rendering;

namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

/// <summary>
///     Plays a <see cref="PsgModule" /> by handing each recorded frame of AY register values straight to
///     RetroSound's ayumi chip core. A PSG dump <em>is</em> the register stream, so there is nothing to emulate
///     above the chip: no Z80, no player scaffold, no beeper, and no machine to detect.
/// </summary>
/// <remarks>
///     The chip runs at <see cref="PsgModule.ChipClockHz" /> — the clock the file's machine marker declares, or
///     the Spectrum's when it carries none. Clock is what sets pitch: the same tone period sounds nearly an
///     octave apart on the two machines (see <see cref="AyChipClocks" />).
/// </remarks>
internal sealed class PsgReplayDriver : IDisposable
{
    private readonly AyYmChipEmulator _chip;
    private readonly PsgModule _module;
    private readonly float[] _renderBuffer;
    private readonly float _stereoSeparation;
    private readonly PlaybackTiming _timing;
    private readonly float _volume;

    private int _frame;

    /// <param name="ayVolume">AY chip level, 1.0 = unity.</param>
    /// <param name="stereoSeparation">AY stereo width: 0 = mono, 1 = the emulator's full ABC panning.</param>
    public PsgReplayDriver(PsgModule module, int sampleRate, float ayVolume = 1f, float stereoSeparation = 1f)
    {
        _module = module;
        _volume = ayVolume;
        _stereoSeparation = Math.Clamp(stereoSeparation, 0f, 1f);
        _timing = new PlaybackTiming(module.FrameRateHz, sampleRate);
        _renderBuffer = new float[_timing.GetSampleFramesPerTick() * 2];
        _chip = new AyYmChipEmulator(
            new AyumiPcmRenderer(),
            new AyYmChipConfiguration(module.ChipClockHz, AyYmChipType.Ay38910));
    }

    /// <summary>The next frame to render — the playback position, in dump frames.</summary>
    public int FrameIndex => _frame;

    public void Dispose() => _chip.Dispose();

    /// <summary>
    ///     Renders the next recorded frame into <paramref name="left" /> / <paramref name="right" />.
    /// </summary>
    /// <returns>The number of sample frames written to each buffer, or 0 once the dump has run out.</returns>
    public int RenderFrame(short[] left, short[] right)
    {
        if (_frame >= _module.FrameCount)
        {
            return 0;
        }

        var registers = new AyRegisterFrame(_module.FrameAt(_frame), _module.EnvelopeShapeWritten[_frame]);
        _frame++;

        var written = _chip.Render(registers, _timing, _renderBuffer);
        AyOutputMix.ApplyVolumeAndStereo(_renderBuffer, written, _volume, _stereoSeparation);
        AyOutputMix.WritePcm16(_renderBuffer, written, left, right);

        return written;
    }

    /// <summary>
    ///     Moves playback to <paramref name="frame" /> without rendering anything. Every frame carries its own
    ///     complete register state, so a seek is a jump rather than a replay — in either direction. The chip is
    ///     reset so no envelope or noise phase carries over from where playback was.
    /// </summary>
    public void SeekToFrame(int frame)
    {
        _frame = Math.Clamp(frame, 0, _module.FrameCount);
        _chip.Reset();
    }
}
