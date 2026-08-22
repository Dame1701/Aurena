// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using RetroSound.Ayumi;
using RetroSound.Core.Models;
using RetroSound.Core.Rendering;

namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

/// <summary>
///     Plays one <see cref="AySong" /> by running its embedded Z80 replay code (on the vendored Ziggy Z80 core),
///     trapping the <c>OUT</c> writes it makes to the AY-3-8910 ports, and rendering them to PCM through
///     RetroSound's ayumi chip core plus the Spectrum beeper.
/// </summary>
/// <remarks>
///     ZX Spectrum and Amstrad CPC both drive the same AY chip but reach it differently: the Spectrum via ports
///     decoded on address lines A15/A14/A1 (register-select A15=A14=1, data A15=1/A14=0 — so 0xFFFD/0xBFFD, but
///     also partial-decode ports like 0xA0FD that fast "digitune" DACs use), the CPC via its 8255 PPI (0xF4xx/
///     0xF6xx/0xF7xx). The machine is detected from the first recognisable access, which also fixes the chip
///     clock (Spectrum 1.77 MHz vs CPC 1.0 MHz).
///     <para>
///         Rendering is normally a single ayumi call per 50 Hz frame from the final register state. When a frame
///         carries many AY writes — the signature of AY-as-DAC "digitune" digital sample playback — it switches to
///         sample-accurate rendering, replaying the timestamped writes one output sample at a time so the ~tens-of-
///         kHz write stream that *is* the audio survives.
///     </para>
/// </remarks>
internal sealed class AyReplayDriver : IDisposable
{
    private const int SpectrumAyClockHz = 1_773_400;
    private const int CpcAyClockHz = 1_000_000;
    private const int SpectrumTStatesPerFrame = 70_000; // 3.5 MHz / 50 Hz
    private const int CpcTStatesPerFrame = 80_000; // 4.0 MHz / 50 Hz

    // Above this many AY writes in one frame the tune is driving the chip as a DAC (a digitune), so switch to
    // per-sample rendering; ordinary tunes write only a handful of registers per frame.
    private const int DigituneWriteThreshold = 100;

    // ZX Spectrum 1-bit beeper (ULA port 0xFE, bit 4 = the speaker). Many Spectrum-games .ay tunes are beeper
    // music, which the AY chip can't voice; this synthesises it from the speaker toggles and mixes it in.
    private const float BeeperGain = 0.4f;
    private const float DcBlockR = 0.995f; // 1-pole DC blocker: removes the static level, passes the toggling
    private readonly float _ayVolume;

    // Per-frame AY writes (T-state within the frame), plus the register state at frame start, for the
    // sample-accurate (digitune) path.
    private readonly List<(int TState, byte Reg, byte Value)> _ayWrites = [];

    // Beeper: speaker-level transitions within the current frame, the level carried across frames, and the
    // DC-blocker filter state (persists across frames).
    private readonly List<(int TState, bool Level)> _beeperTransitions = [];
    private readonly float _beeperVolume;
    private readonly Z80 _cpu = new();
    private readonly int _framesPerTick;
    private readonly byte[] _frameStartRegisters = new byte[AyRegisterFrame.RegisterCount];
    private readonly byte[] _mem = new byte[65536];
    private readonly float[] _oneSample = new float[2];
    private readonly PlaybackTiming _perSampleTiming; // 1 sample/tick (digitune path)
    private readonly byte[] _registers = new byte[AyRegisterFrame.RegisterCount];
    private readonly float[] _renderBuffer;

    private readonly AySong _song;
    private readonly float _stereoSeparation;
    private readonly PlaybackTiming _timing; // whole-frame timing (fast path)
    private bool _beeperLevel;

    private AyYmChipEmulator? _chip;
    private Machine _chipMachine = Machine.Unknown;
    // Port A starts in output mode: with no firmware ROM in the .ay environment, rips assume the boot-time
    // PPI configuration the real firmware leaves behind (A = output to the PSG).
    private bool _cpcPortAInput;

    private byte _cpcPortALatch;
    private byte _cpcPortCLatch;
    private int _cpcPsgFunction;
    private float _dcPrevIn;
    private float _dcPrevOut;
    private bool _envelopeShapeWritten;
    private byte _selectedRegister;

    // The last speaker-bit level seen by the OUT trap, used only to recognise a *genuine* speaker toggle for
    // BeeperToggleCount — the ULA port 0xFE also carries the border colour (bits 0-2), so an AY tune that
    // merely sets the border must not be mistaken for a beeper tune. Separate from _beeperLevel (the render
    // path's carried level) so detection and rendering don't tread on each other.
    private bool _speakerBitLevel;

    /// <param name="ayVolume">
    ///     AY chip level, 1.0 = unity. The Spectrum's fixed beeper/AY balance was a known
    ///     hardware weakness, so the two sources are levelled independently.
    /// </param>
    /// <param name="beeperVolume">Beeper level, 1.0 = unity.</param>
    /// <param name="stereoSeparation">AY stereo width: 0 = mono, 1 = the emulator's full ABC panning.</param>
    public AyReplayDriver(
        AySong song,
        int sampleRate,
        float ayVolume = 1f,
        float beeperVolume = 1f,
        float stereoSeparation = 1f)
    {
        _song = song;
        _ayVolume = ayVolume;
        _beeperVolume = beeperVolume;
        _stereoSeparation = Math.Clamp(stereoSeparation, 0f, 1f);
        _timing = new PlaybackTiming(50.0, sampleRate);
        _perSampleTiming = new PlaybackTiming(sampleRate, sampleRate); // exactly one sample per tick
        _framesPerTick = _timing.GetSampleFramesPerTick();
        _renderBuffer = new float[_framesPerTick * 2];

        // Each memory access costs 3 T-states (Ziggy's Z80 relies on these callbacks to add them; its opcode
        // timings assume it). Without this the CPU undercounts cycles and cycle-paced code — digitunes — runs
        // far too fast. No ULA contention: .ay players run uncontended, and we don't model the video beam.
        _cpu.PeekByte = a =>
        {
            _cpu.TStates += 3;
            return _mem[a];
        };
        _cpu.PokeByte = (a, v) =>
        {
            _cpu.TStates += 3;
            _mem[a] = v;
        };
        _cpu.PeekWord = a => (ushort)(_cpu.PeekByte(a) | _cpu.PeekByte((ushort)(a + 1)) << 8);
        _cpu.PokeWord = (a, v) =>
        {
            _cpu.PokeByte(a, (byte)v);
            _cpu.PokeByte((ushort)(a + 1), (byte)(v >> 8));
        };
        _cpu.Contend = (_, _, _) => { };
        _cpu.In = OnIn;
        _cpu.Out = OnOut;
        _cpu.InstructionFetchSignal = () => { };
        _cpu.TapeEdgeDetection = () => { };
        _cpu.TapeEdgeDecA = () => { };
        _cpu.TapeEdgeCpA = () => { };

        Reset();
    }

    /// <summary>
    ///     True once the emulated CPU has thrown. The driver then renders silence rather than propagating the
    ///     fault up through the render thread.
    /// </summary>
    public bool Faulted { get; private set; }

    // Sound-source signals, accumulated across every frame the driver runs (never cleared per frame, only at
    // Reset). They let the scan-time detector tell an AY-chip tune from a pure ZX Spectrum 1-bit *beeper*
    // tune: both are ".ay" files, but a beeper tune never writes an AY sound register — it drives the ULA
    // speaker at audio rate. SawAyWrite is decisive for "not beeper"; BeeperToggleCount must clear a threshold
    // so a stray click/border-poke isn't mistaken for beeper *music* (see AyMachineDetector).
    internal bool SawAyWrite { get; private set; }
    internal int BeeperToggleCount { get; private set; }

    /// <summary>The machine the replay code was detected as targeting (Spectrum vs CPC), for diagnostics.</summary>
    internal string DetectedMachine => TargetMachine.ToString();

    /// <summary>
    ///     The detected target machine as a value, or <see cref="Machine.Unknown" /> until the first
    ///     recognised port access resolves it. Used by the scan-time platform detector.
    /// </summary>
    internal Machine TargetMachine { get; private set; } = Machine.Unknown;

    internal string? LastFault { get; private set; }

    private int FrameTStateBudget =>
        TargetMachine == Machine.Cpc ? CpcTStatesPerFrame : SpectrumTStatesPerFrame;

    // A HALT inside the song's own code (not the bootstrap) is a native main-loop player expecting hardware-
    // rate interrupts. The scaffold's HALT sits within the bootstrap bytes (PC <= 0x000D).
    private bool IsHaltedInNativeCode => _cpu is
    {
        IsHalted: true,
        Regs.Pc: > 0x000D
    };

    public void Dispose() => _chip?.Dispose();

    /// <summary>
    ///     Loads the song into memory behind the canonical .ay player scaffold, leaving the CPU parked at the
    ///     scaffold's entry so the first rendered frame runs the song's init routine.
    /// </summary>
    public void Reset()
    {
        _cpu.HardReset();
        TargetMachine = Machine.Unknown;
        _selectedRegister = 0;
        _cpcPortALatch = 0;
        _cpcPortCLatch = 0;
        _cpcPortAInput = false;
        _cpcPsgFunction = 0;
        _beeperTransitions.Clear();
        _beeperLevel = false;
        _speakerBitLevel = false;
        SawAyWrite = false;
        BeeperToggleCount = 0;
        _dcPrevIn = 0f;
        _dcPrevOut = 0f;
        Array.Clear(_registers);

        // ROM area reads as RET so stray calls into it return harmlessly; RAM is zeroed.
        Array.Clear(_mem);
        Array.Fill(_mem, (byte)0xC9, 0, 0x4000);
        _mem[0x0038] = 0xFB; // IM 1 vector: EI then RET (RET already there from the fill).

        foreach (var block in _song.Blocks)
        {
            // A block's declared length can run past the top of the 64K space; map only what fits.
            var fit = Math.Min(block.Data.Length, 65536 - block.Address);
            for (var i = 0; i < fit; i++)
            {
                _mem[block.Address + i] = block.Data[i];
            }
        }

        // The bootstrap goes in last — the player owns 0x0000, even if a block loaded over it.
        var scaffold = BuildScaffold();
        Array.Copy(scaffold, _mem, scaffold.Length);

        // Spec'd register state at init: every pair holds HiReg/LoReg, stack from the song, PC at 0x0000.
        var seed = (ushort)(_song.HiReg << 8 | _song.LoReg);
        _cpu.Regs.Af = seed;
        _cpu.Regs.Bc = seed;
        _cpu.Regs.De = seed;
        _cpu.Regs.Hl = seed;
        _cpu.Regs.Ix = seed;
        _cpu.Regs.Iy = seed;
        _cpu.Regs.AfShadow = seed;
        _cpu.Regs.BcShadow = seed;
        _cpu.Regs.DeShadow = seed;
        _cpu.Regs.HlShadow = seed;
        _cpu.Regs.Sp = _song.StackAddress == 0 ? (ushort)0xFFFF : _song.StackAddress;
        _cpu.Regs.Pc = 0x0000;

        Faulted = false;
    }

    // The bootstrap loop the emulated CPU runs. With an interrupt routine:
    //   DI / CALL init / loop: EI / HALT / CALL interrupt / JR loop
    // Without one: DI / CALL init / loop: EI / HALT / JR loop
    //
    // It deliberately does NOT set the interrupt mode — the init routine chooses it, and clobbering that
    // breaks IM 2 players (Artura). At the reset default IM 0, an accepted interrupt reads 0xFF off the open
    // data bus = RST 0x38, i.e. it behaves like IM 1; the 0x38 vector (EI;RET) just re-enables and returns.
    private byte[] BuildScaffold()
    {
        var init = _song.InitAddress;
        var intr = _song.InterruptAddress;

        return intr != 0
            ?
            [
                0xF3, // DI
                0xCD, (byte)(init & 0xFF), (byte)(init >> 8), // CALL init
                0xFB, // EI                         <- loop (0x04)
                0x76, // HALT
                0xCD, (byte)(intr & 0xFF), (byte)(intr >> 8), // CALL interrupt
                0x18, 0xF9 // JR loop (back to 0x04)
            ]
            :
            [
                0xF3, // DI
                0xCD, (byte)(init & 0xFF), (byte)(init >> 8), // CALL init
                0xFB, // EI                         <- loop (0x04)
                0x76, // HALT
                0x18, 0xFC // JR loop (back to 0x04)
            ];
    }

    /// <summary>
    ///     Advances one 50 Hz frame of the emulated CPU only — the port writes it makes resolve
    ///     <see cref="TargetMachine" /> — without rendering any audio. Used by the scan-time machine detector,
    ///     which reads the detected machine and discards the sound, so it must not pay for the ayumi/beeper DSP
    ///     that <see cref="RenderFrame" /> runs. Matters most for pure-beeper tunes, which never resolve a
    ///     machine and so run the full frame cap.
    /// </summary>
    internal void RunDetectionFrame()
    {
        // The per-frame write lists accumulate via the OUT trap; clear them each frame so they stay bounded
        // across the (up to) 50 detection frames a never-resolving beeper tune runs.
        _beeperTransitions.Clear();
        _ayWrites.Clear();
        _cpu.TStates = 0; // frame-relative timing, as RunFrameCpu's slice loop expects

        if (!Faulted)
        {
            RunGuarded(RunFrameCpu);
        }
    }

    /// <summary>
    ///     Advances one 50 Hz frame: fires the hardware interrupt, runs the emulated player for one frame of CPU
    ///     time, then renders the resulting audio into <paramref name="left" /> / <paramref name="right" />.
    /// </summary>
    /// <returns>The number of sample frames written to each channel buffer.</returns>
    public int RenderFrame(short[] left, short[] right)
    {
        _envelopeShapeWritten = false;
        _beeperTransitions.Clear();
        _ayWrites.Clear();
        Array.Copy(_registers, _frameStartRegisters, _registers.Length);
        _cpu.TStates = 0; // frame-relative timing, so writes are timestamped within [0, budget)

        if (!Faulted)
        {
            RunGuarded(RunFrameCpu);
        }

        var chip = EnsureChip();
        var written = _ayWrites.Count > DigituneWriteThreshold
            ? RenderSampleAccurate(chip)
            : chip.Render(new AyRegisterFrame(_registers, _envelopeShapeWritten), _timing, _renderBuffer);

        ApplyAyVolumeAndStereo(written);
        OverlayBeeper(written);

        for (var i = 0; i < written; i++)
        {
            left[i] = ToPcm16(_renderBuffer[i * 2]);
            right[i] = ToPcm16(_renderBuffer[i * 2 + 1]);
        }

        return written;
    }

    // One frame of CPU. Spectrum drives the music on one 50 Hz interrupt; CPC runs six 300 Hz slices (its
    // music plays *under* interrupts). A HALT parks the CPU until the next slice's interrupt — that idle time
    // is what paces the music. A CPU found HALTing outside the scaffold (a native main-loop player) is woken
    // each slice so it sees native interrupt timing.
    private void RunFrameCpu()
    {
        var slices = TargetMachine == Machine.Cpc ? 6 : 1;
        var sliceBudget = FrameTStateBudget / slices;

        for (var slice = 0; slice < slices; slice++)
        {
            if ((slice == 0 || IsHaltedInNativeCode) && _cpu.Iff1)
            {
                RouteIm2InterruptToHandler();
                _cpu.Interrupt(); // wakes any HALT and vectors per the tune's own IM
            }

            var sliceEnd = (slice + 1) * sliceBudget;
            while (_cpu.TStates < sliceEnd && !_cpu.IsHalted)
            {
                _cpu.Step();
            }
        }
    }

    // Some game rips install their own IM2 handler + main loop (init never returns to the scaffold, so the
    // scaffold's CALL-interrupt never runs), and set I to a vector-table page that lived in the game's RAM
    // but points into our ROM area — where the 0xC9 fill makes the vector read as garbage, so the periodic
    // interrupt never reaches the music. The .ay environment is responsible for routing the interrupt to the
    // declared handler, so when a tune is in IM2 with its vector page in ROM (I < 0x40 — no real table can
    // live there), point (I*256 + 0xFF) at InterruptAddress. Self-running IM2 tunes (InterruptAddress == 0)
    // and tunes with a genuine RAM table (I >= 0x40) are left untouched.
    private void RouteIm2InterruptToHandler()
    {
        var intr = _song.InterruptAddress;
        // Only when the tune runs its own loop (PC in native code, not the scaffold, whose CALL-interrupt
        // already drives the handler — routing there too would double-invoke it).
        if (intr == 0 || _cpu.InterruptMode != 2 || _cpu.Regs.I >= 0x40 || _cpu.Regs.Pc <= 0x000D)
        {
            return;
        }

        var ptr = (ushort)(_cpu.Regs.I << 8 | 0xFF);
        _mem[ptr] = (byte)intr;
        _mem[(ushort)(ptr + 1)] = (byte)(intr >> 8);
    }

    // Replays the frame's timestamped AY writes one output sample at a time, so a DAC-style write stream is
    // reproduced rather than collapsed to a single per-frame snapshot. Costs one ayumi call per sample —
    // acceptable because only digitunes take this path; a normal tune uses the single-call fast path.
    private int RenderSampleAccurate(AyYmChipEmulator chip)
    {
        var Regs = _frameStartRegisters;
        var budget = FrameTStateBudget;
        var wi = 0;

        for (var s = 0; s < _framesPerTick; s++)
        {
            var sampleT = (long)s * budget / _framesPerTick;
            var envelopeWritten = false;
            while (wi < _ayWrites.Count && _ayWrites[wi].TState <= sampleT)
            {
                var w = _ayWrites[wi];
                Regs[w.Reg] = w.Value;
                if (w.Reg == 13)
                {
                    envelopeWritten = true;
                }

                wi++;
            }

            chip.Render(new AyRegisterFrame(Regs, envelopeWritten), _perSampleTiming, _oneSample);
            _renderBuffer[s * 2] = _oneSample[0];
            _renderBuffer[s * 2 + 1] = _oneSample[1];
        }

        return _framesPerTick;
    }

    // Scales the AY output and adjusts its stereo width via mid/side (0 = mono, 1 = full ABC panning). The
    // beeper is mono and mixed in afterwards.
    private void ApplyAyVolumeAndStereo(int sampleFrames)
    {
        for (var i = 0; i < sampleFrames; i++)
        {
            var l = _renderBuffer[i * 2] * _ayVolume;
            var r = _renderBuffer[i * 2 + 1] * _ayVolume;
            var mid = (l + r) * 0.5f;
            var side = (l - r) * 0.5f * _stereoSeparation;
            _renderBuffer[i * 2] = mid + side;
            _renderBuffer[i * 2 + 1] = mid - side;
        }
    }

    // Mixes the 1-bit beeper into the AY float buffer through a DC-blocking high-pass, so a speaker held
    // steady adds nothing and only the toggling sounds.
    private void OverlayBeeper(int sampleFrames)
    {
        if (sampleFrames <= 0)
        {
            return;
        }

        var frameLen = FrameTStateBudget;
        var level = _beeperLevel;
        var transitionIndex = 0;

        for (var i = 0; i < sampleFrames; i++)
        {
            var tStateAtSample = (long)i * frameLen / sampleFrames;
            while (transitionIndex < _beeperTransitions.Count &&
                   _beeperTransitions[transitionIndex].TState <= tStateAtSample)
            {
                level = _beeperTransitions[transitionIndex].Level;
                transitionIndex++;
            }

            var raw = level ? 1f : 0f;
            var filtered = raw - _dcPrevIn + DcBlockR * _dcPrevOut;
            _dcPrevIn = raw;
            _dcPrevOut = filtered;

            var beep = filtered * BeeperGain * _beeperVolume;
            _renderBuffer[i * 2] += beep;
            _renderBuffer[i * 2 + 1] += beep;
        }

        while (transitionIndex < _beeperTransitions.Count)
        {
            level = _beeperTransitions[transitionIndex].Level;
            transitionIndex++;
        }

        _beeperLevel = level;
    }

    // Build the chip lazily so the detected machine's clock (Spectrum vs CPC) is known first, and rebuild it
    // if detection lands only after the first render.
    private AyYmChipEmulator EnsureChip()
    {
        if (_chip != null && _chipMachine == TargetMachine)
        {
            return _chip;
        }

        _chip?.Dispose();
        _chipMachine = TargetMachine;
        var clock = TargetMachine == Machine.Cpc ? CpcAyClockHz : SpectrumAyClockHz;
        _chip = new AyYmChipEmulator(
            new AyumiPcmRenderer(),
            new AyYmChipConfiguration(clock, AyYmChipType.Ay38910));
        return _chip;
    }

    private void RunGuarded(Action step)
    {
        try
        {
            step();
        }
        catch (Exception ex)
        {
            if (LastFault == null)
            {
                LastFault = $"{ex.GetType().Name}: {ex.Message} @PC=0x{_cpu.Regs.Pc:X4}";
            }

            Faulted = true;
        }
    }

    private byte OnIn(ushort addr)
    {
        if (TargetMachine == Machine.Cpc)
        {
            return CpcPortRead(addr);
        }

        // Spectrum ULA (any even port): idle keyboard read (bits 0-4 = 1, no key held). The default 0x00
        // means "all keys pressed", stranding title/menu players that poll the keyboard before starting.
        return (addr & 0x0001) == 0 ? (byte)0xBF : (byte)0xFF;
    }

    private void OnOut(ushort addr, byte value)
    {
        // Beeper: writes to the ULA port (low byte 0xFE), bit 4 the speaker. Not a CPC concept; AY ports are
        // odd (0xFD) so never collide.
        if (TargetMachine != Machine.Cpc && (addr & 0xFF) == 0xFE)
        {
            var speakerLevel = (value & 0x10) != 0;
            _beeperTransitions.Add((_cpu.TStates, speakerLevel));

            // Count only actual changes of the speaker bit: a static write (e.g. setting only the border) is
            // not beeper activity. Beeper *music* toggles the speaker at audio rate, so a high count is what
            // separates it from an incidental click — the detector applies the threshold.
            if (speakerLevel != _speakerBitLevel)
            {
                BeeperToggleCount++;
                _speakerBitLevel = speakerLevel;
            }
        }

        if (TargetMachine == Machine.Unknown)
        {
            TargetMachine = ClassifyPort(addr);
        }

        // Still Unknown means this OUT matched neither the CPC PPI nor the Spectrum AY decode — it isn't an
        // AY register write (a pure beeper write lands here, already captured above), so ignore it. Throwing
        // here would fault the whole tune on its first non-AY port write, silencing beeper-led players.
        switch (TargetMachine)
        {
            case Machine.Spectrum:
                DecodeSpectrum(addr, value);
                break;
            case Machine.Cpc:
                DecodeCpc(addr, value);
                break;
        }
    }

    // CPC is identified by its PPI *data* (0xF4xx, port A) and *function* (0xF6xx, port C) ports — every CPC
    // AY driver uses both. The PPI *control* port (0xF7xx) is deliberately NOT a trigger: some Spectrum beeper
    // tunes hit 0xF7FF incidentally, and misreading that as CPC suppresses their beeper. Everything else with
    // A15 set and A1 clear is the Spectrum AY (partial-decoded, so not just 0xFF/0xBF).
    private static Machine ClassifyPort(ushort port)
    {
        var high = port & 0xFF00;
        if (high is 0xF400 or 0xF600)
        {
            return Machine.Cpc;
        }

        return (port & 0x8002) == 0x8000 ? Machine.Spectrum : Machine.Unknown;
    }

    // Spectrum AY decode by address lines: register-select needs A15=A14=1, data-write A15=1/A14=0, both with
    // A1=0. Fast digitunes use partial decoding (the AY ignores the other high bits) so hit ports like 0xA0FD.
    private void DecodeSpectrum(ushort port, byte value)
    {
        switch (port & 0xC002)
        {
            case 0xC000:
                _selectedRegister = (byte)(value & 0x0F);
                break;
            case 0x8000:
                WriteRegister(_selectedRegister, value);
                break;
        }
    }

    // The CPC reaches the AY through its 8255 PPI (semantics mirrored from MonoCPC's PPI.cs/PSG.cs): port A
    // (0xF4xx) is the data latch, port C (0xF6xx) latches the function (bits 7:6 — 1=read, 2=write, 3=select)
    // and applies it, and the control port (0xF7xx) does 8255 mode-set (bit7=1, resets latches) or single-bit
    // set/reset on port C.
    private void DecodeCpc(ushort port, byte value)
    {
        switch (port & 0xFF00)
        {
            case 0xF400: // PPI port A
                _cpcPortALatch = value;
                if (!_cpcPortAInput)
                {
                    CpcPsgWriteValue(value);
                }

                break;

            case 0xF600: // PPI port C
                _cpcPortCLatch = value;
                _cpcPsgFunction = value >> 6 & 0x03;
                CpcPsgWriteValue(_cpcPortALatch);
                break;

            case 0xF700: // PPI control
                if ((value & 0x80) != 0)
                {
                    _cpcPortAInput = (value & 0x10) != 0;
                    _cpcPortALatch = 0;
                    _cpcPortCLatch = 0;
                    _cpcPsgFunction = 0;
                }
                else
                {
                    var bit = value >> 1 & 0x07;
                    if ((value & 0x01) != 0)
                    {
                        _cpcPortCLatch |= (byte)(1 << bit);
                    }
                    else
                    {
                        _cpcPortCLatch &= (byte)~(1 << bit);
                    }

                    _cpcPsgFunction = _cpcPortCLatch >> 6 & 0x03;
                    CpcPsgWriteValue(_cpcPortALatch);
                }

                break;
        }
    }

    private void CpcPsgWriteValue(byte value)
    {
        switch (_cpcPsgFunction)
        {
            case 0x02:
                WriteRegister(_selectedRegister, value);
                break;
            case 0x03:
                _selectedRegister = (byte)(value & 0x0F);
                break;
        }
    }

    // IN from the PPI: port A returns the selected AY register (input mode + read function; reg 14 keyboard
    // reads no-key 0xFF), port C returns its latch (players read-modify-write it), port B bit4 = 50 Hz refresh.
    private byte CpcPortRead(ushort addr)
    {
        switch (addr & 0xFF00)
        {
            case 0xF400:
                return _cpcPortAInput && _cpcPsgFunction == 0x01
                    ? _selectedRegister < AyRegisterFrame.RegisterCount ? _registers[_selectedRegister] : (byte)0xFF
                    : _cpcPortALatch;
            case 0xF500:
                return 0x1E;
            case 0xF600:
                return _cpcPortCLatch;
            default:
                return 0xFF;
        }
    }

    private void WriteRegister(byte register, byte value)
    {
        if (register >= AyRegisterFrame.RegisterCount)
        {
            return; // registers 14/15 are the AY I/O ports, not sound — ignore
        }

        _registers[register] = value;
        if (register == 13)
        {
            _envelopeShapeWritten = true; // rewriting R13 restarts the envelope even with the same value
        }

        SawAyWrite = true; // a real AY sound-register write — this tune drives the chip, not just the beeper
        _ayWrites.Add((_cpu.TStates, register, value));
    }

    private static short ToPcm16(float sample) =>
        (short)Math.Clamp(sample * 32767f, short.MinValue, short.MaxValue);

    internal enum Machine
    {
        Unknown,
        Spectrum,
        Cpc
    }
}