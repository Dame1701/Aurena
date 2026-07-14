// --------------------------------------------------------------
//  Copyright (c) 2009 Arjun Nair, Ziggy / Zero-Emulator
//  github.com/ArjunNair/Zero-Emulator, MIT licensed.
// --------------------------------------------------------------

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

public delegate byte ReadByteCallback(ushort addr);

public delegate ushort ReadWordCallback(ushort addr);

public delegate void WriteByteCallback(ushort addr, byte val);

public delegate void WriteWordCallback(ushort addr, ushort val);

public delegate void ContendCallback(int reg, int times, int count);

public delegate byte InCallback(ushort addr);

public delegate void OutCallback(ushort addr, byte val);

public delegate void InstructionFetchCallback();

public delegate void TapeEdgeDetectionCallback();

public delegate void TapeEdgeDecACallback();

public delegate void TapeEdgeCpACallback();

public struct Z80Registers
{
    public ushort Sp, Pc, Ix, Iy;
    public ushort AfShadow, BcShadow, DeShadow, HlShadow;
    public ushort MemPtr;
    public byte A;
    public byte B, C;
    public byte H, L;
    public byte D, E;
    public byte I, R;
    public byte RBit7;
    public byte Q;
    public bool ModifiedF;
    private byte _f;

    public byte F
    {
        get => _f;
        set
        {
            _f = value;
            ModifiedF = true;
        }
    }

    public byte Ixh
    {
        get => (byte)(Ix >> 8);
        set => Ix = (ushort)(Ix & 0x00ff | value << 8);
    }

    public byte Ixl
    {
        get => (byte)Ix;
        set => Ix = (ushort)(Ix & 0xff00 | value);
    }

    public byte Iyh
    {
        get => (byte)(Iy >> 8);
        set => Iy = (ushort)(Iy & 0x00ff | value << 8);
    }

    public byte Iyl
    {
        get => (byte)Iy;
        set => Iy = (ushort)(Iy & 0xff00 | value);
    }

    public ushort Ir => (ushort)(I << 8 | R & 0x7f | RBit7 & 0x80);

    public ushort Af
    {
        get => (ushort)(A << 8 | F);
        set
        {
            A = (byte)((value & 0xff00) >> 8);
            F = (byte)(value & 0x00ff);
        }
    }

    public ushort Bc
    {
        get => (ushort)(B << 8 | C);
        set
        {
            B = (byte)((value & 0xff00) >> 8);
            C = (byte)(value & 0x00ff);
        }
    }

    public ushort De
    {
        get => (ushort)(D << 8 | E);
        set
        {
            D = (byte)((value & 0xff00) >> 8);
            E = (byte)(value & 0x00ff);
        }
    }

    public ushort Hl
    {
        get => (ushort)(H << 8 | L);
        set
        {
            H = (byte)((value & 0xff00) >> 8);
            L = (byte)(value & 0x00ff);
        }
    }
}

public class Z80
{

    // -----------------------------------------------------
    // Bit |  7  |  6  |  5  |  4  |  3  |  2  |  1  |  0  |
    // -----------------------------------------------------
    // Flag|  S  |  Z  | F5  |  H  | F3  | P/V |  N  |  C  |
    // -----------------------------------------------------
    private const byte BitFCarry = 0x01;
    private const byte BitFNeg = 0x02;
    private const byte BitFParity = 0x04;
    private const byte BitF3 = 0x08;
    private const byte BitFHalf = 0x10;
    private const byte BitF5 = 0x20;
    private const byte BitFZero = 0x40;
    private const byte BitFSign = 0x80;

    private const int Bit11 = 0x800;
    private const int Bit13 = 0x2000;
    private readonly byte[] _halfcarryAdd =
    [
        0,
        BitFHalf,
        BitFHalf,
        BitFHalf,
        0,
        0,
        0,
        BitFHalf
    ];
    private readonly byte[] _halfcarrySub =
    [
        0,
        0,
        BitFHalf,
        0,
        BitFHalf,
        0,
        BitFHalf,
        BitFHalf
    ];
    private readonly byte[] _overflowAdd =
    [
        0,
        0,
        0,
        BitFParity,
        BitFParity,
        0,
        0,
        0
    ];
    private readonly byte[] _overflowSub =
    [
        0,
        BitFParity,
        0,
        0,
        0,
        0,
        BitFParity,
        0
    ];

    //Tables for parity and flags. Pretty much taken from Fuse.
    private readonly byte[] _parity = new byte[256];
    private readonly byte[] _sz53 = new byte[256];
    private readonly byte[] _sz53P = new byte[256];
    private ushort _addr;

    //Temp placeholders for flag operations.
    private int _carry, _half;

    private int _disp; //used later on to calculate relative jumps and read multiple opcodes 
    private byte _val; //temp storage

    public bool And32Or64; //tape trap acceleration
    public ContendCallback Contend = null!;

    public bool Iff1, Iff2; //iff_1 = internal flip flop for interrupts. iff_2 = Temp flip-flop
    public InCallback In = null!;
    public InstructionFetchCallback InstructionFetchSignal = null!;
    public byte InterruptCount; //used for re-triggered interrupts

    //Interrupts
    //ref: http://z80.info/zip/z80-interrupts_rewritten.pdf
    public byte InterruptMode; //0 = IM0, 1 = IM1, 2 = IM2
    public bool IsHalted; //true if HALT instruction is being processed  
    public OutCallback Out = null!;

    //Parity/Overflow flag needs to be rest if there is an interrupt, right after
    //LD A, R or LD A, I
    //Reference: https://worldofspectrum.org/forums/discussion/4971/
    public bool ParityBitNeedsReset;

    public ReadByteCallback PeekByte = null!;
    public ReadWordCallback PeekWord = null!;
    public WriteByteCallback PokeByte = null!;
    public WriteWordCallback PokeWord = null!;
    public Z80Registers Regs;
    public TapeEdgeCpACallback? TapeEdgeCpA;
    public TapeEdgeDecACallback? TapeEdgeDecA;
    public TapeEdgeDetectionCallback? TapeEdgeDetection;
    //Clock state
    public int TStates; //opcode t-states
    public Z80()
    {
        //Build Parity Table
        int i, j, k;
        byte p;

        for (i = 0; i < 256; i++)
        {
            _sz53[i] = (byte)(i & (BitF3 | BitF5 | BitFSign));
            j = i;
            p = 0;
            for (k = 0; k < 8; k++)
            {
                p ^= (byte)(j & 1);
                j >>= 1;
            }
            _parity[i] = (byte)(p > 0 ? 0 : BitFParity);
            _sz53P[i] = (byte)(_sz53[i] | _parity[i]);
        }

        _sz53[0] |= BitFZero;
        _sz53P[0] |= BitFZero;

        //All registers are set to 0xffff during a cold boot
        //http://worldofspectrum.org/forums/showthread.php?t=34574&page=3
        Regs.Sp = 0xffff;
        Regs.Iy = 0xffff;
        Regs.Ix = 0xffff;

        Regs.Af = 0xffff;
        Regs.Bc = 0xffff;
        Regs.De = 0xffff;
        Regs.Hl = 0xffff;

        Exx();
        ex_af_af();

        Regs.Af = 0xffff;
        Regs.Bc = 0xffff;
        Regs.De = 0xffff;
        Regs.Hl = 0xffff;

        Regs.Pc = 0;
        InterruptMode = 0;
        Regs.I = 0;
        Regs.R = 0;
        Regs.RBit7 = 0;
        Regs.MemPtr = 0;
        Iff1 = false;
        Iff2 = false;
    }

    public void HardReset()
    {
        //RESET behaviour
        //http://worldofspectrum.org/forums/showthread.php?t=34574&page=3
        Regs.Sp = 0xffff;
        Regs.Iy = 0xffff;
        Regs.Ix = 0xffff;

        Regs.Af = 0xffff;
        Regs.Bc = 0xffff;
        Regs.De = 0xffff;
        Regs.Hl = 0xffff;

        Exx();
        ex_af_af();

        Regs.Af = 0xffff;
        Regs.Bc = 0xffff;
        Regs.De = 0xffff;
        Regs.Hl = 0xffff;
        Regs.ModifiedF = false;
        Regs.Q = 0;

        Regs.Pc = 0;
        InterruptMode = 0;
        Regs.I = 0;
        Regs.R = 0;
        Regs.RBit7 = 0;
        Regs.MemPtr = 0;
        Iff1 = false;
        Iff2 = false;
    }

    public void UserReset()
    {
        //Special/User reset
        //http://worldofspectrum.org/forums/showthread.php?t=34574&page=3
        Regs.Pc = 0;
        InterruptMode = 0;
        InterruptCount = 0;
        Regs.I = 0;
        Regs.R = 0;
        Regs.RBit7 = 0;
        Regs.MemPtr = 0;
        Iff1 = false;
        Iff2 = false;
        Regs.ModifiedF = false;
        Regs.Q = 0;
    }

    public void Interrupt()
    {
        Regs.R++;
        Regs.ModifiedF = false;
        Regs.Q = 0;

        //Disable interrupts
        Iff1 = false;
        Iff2 = false;

        if (IsHalted)
        {
            IsHalted = false;
        }

        if (InterruptMode < 2) //IM0 = IM1 for our purpose
        {
            Trigger_IM_1();
        }
        else //IM 2
        {
            Trigger_IM_2();
        }
    }

    public void Exx()
    {
        ushort temp;
        temp = Regs.HlShadow;
        Regs.HlShadow = Regs.Hl;
        Regs.Hl = temp;

        temp = Regs.DeShadow;
        Regs.DeShadow = Regs.De;
        Regs.De = temp;

        temp = Regs.BcShadow;
        Regs.BcShadow = Regs.Bc;
        Regs.Bc = temp;
    }

    public void ex_af_af()
    {
        var temp = Regs.AfShadow;
        Regs.AfShadow = Regs.Af;
        Regs.Af = temp;
    }

    //Reads next instruction from address pointed to by regs.PC
    public int FetchInstruction()
    {
        Regs.R++;
        InstructionFetchSignal(); //Raise the instruction fetch signal for debugging, rzx etc...
        var b = PeekByte(Regs.Pc);

        if (!IsHalted)
            Regs.Pc = (ushort)(Regs.Pc + 1);

        TStates++; //effectively, totalTStates + 4 because PeekByte does the other 3
        return b;
    }

    //IM 0, IM 1, IM 2 and  NMI described here:
    //https://www.worldofspectrum.org/faq/reference/z80reference.htm
    public void Trigger_IM_1()
    {
        //Perform a RST 0x038
        PushStack(Regs.Pc);
        TStates += 7;
        Regs.Pc = 0x38;
        Regs.MemPtr = Regs.Pc;
    }

    public void Trigger_IM_2()
    {
        //In reality the I is paired with whatever's on the databus to produce
        //the 16 bit pointer, but 0xff works just fine because that's the speccy's
        //default state when no peripherals are attached (see ref above).
        var ptr = (ushort)(Regs.I << 8 | 0xff);
        PushStack(Regs.Pc);
        Regs.Pc = PeekWord(ptr);
        TStates += 7;
        Regs.MemPtr = Regs.Pc;
    }

    public void Nmi()
    {
        Iff1 = false;
        IsHalted = false;
        PushStack(Regs.Pc);
        TStates += 5;
        Regs.Pc = 0x66;
        Regs.MemPtr = Regs.Pc;
    }

    public byte Inc(byte reg)
    {

        reg++;
        Regs.F = (byte)(Regs.F & BitFCarry | (reg == 0x80 ? BitFParity : 0) |
                        ((reg & 0x0f) > 0 ? 0 : BitFHalf));
        Regs.F |= _sz53[reg];
        return reg;
    }

    public byte Dec(byte reg)
    {
        Regs.F = (byte)(Regs.F & BitFCarry | ((reg & 0x0f) > 0 ? 0 : BitFHalf) | BitFNeg);
        reg--;
        Regs.F |= (byte)(reg == 0x7f ? BitFParity : 0);
        Regs.F |= _sz53[reg];
        return reg;
    }

    //16 bit addition (no carry)
    public ushort Add_RR(ushort rr1, ushort rr2)
    {
        var add16Temp = rr1 + rr2;
        var lookup = (byte)((rr1 & 0x0800) >> 11 | (rr2 & 0x0800) >> 10 | (add16Temp & 0x0800) >> 9);
        rr1 = (ushort)add16Temp;
        Regs.F = (byte)(Regs.F & (BitFParity | BitFZero | BitFSign) | ((add16Temp & 0x10000) > 0 ? BitFCarry : 0) |
                        add16Temp >> 8 & (BitF3 | BitF5) | _halfcarryAdd[lookup]);
        return rr1;
    }

    //8 bit add to accumulator (no carry)
    public void Add_R(byte reg)
    {
        var addtemp = Regs.A + reg;
        var lookup = (byte)((Regs.A & 0x88) >> 3 | (reg & 0x88) >> 2 | (addtemp & 0x88) >> 1);
        Regs.A = (byte)(addtemp & 0xff);
        Regs.F = (byte)(((addtemp & 0x100) > 0 ? BitFCarry : 0) | _halfcarryAdd[lookup & 0x07] |
                        _overflowAdd[lookup >> 4] | _sz53[Regs.A]);
    }

    //Add with carry into accumulator
    public void Adc_R(byte reg)
    {
        var adctemp = Regs.A + reg + (Regs.F & BitFCarry);
        var lookup = (byte)((Regs.A & 0x88) >> 3 | (reg & 0x88) >> 2 | (adctemp & 0x88) >> 1);
        Regs.A = (byte)(adctemp & 0xff);
        Regs.F = (byte)(((adctemp & 0x100) > 0 ? BitFCarry : 0) | _halfcarryAdd[lookup & 0x07] |
                        _overflowAdd[lookup >> 4] | _sz53[Regs.A]);
    }

    //Add with carry into regs.HL
    public void Adc_RR(ushort reg)
    {
        var add16Temp = Regs.Hl + reg + (Regs.F & BitFCarry);
        var lookup = (byte)((Regs.Hl & 0x8800) >> 11 | (reg & 0x8800) >> 10 | (add16Temp & 0x8800) >> 9);
        Regs.Hl = (ushort)add16Temp;
        Regs.F = (byte)(((add16Temp & 0x10000) > 0 ? BitFCarry : 0) | _overflowAdd[lookup >> 4] |
                        Regs.H & (BitF3 | BitF5 | BitFSign) |
                        _halfcarryAdd[lookup & 0x07] | (Regs.Hl > 0 ? 0 : BitFZero));
    }

    //8 bit subtract to accumulator (no carry)
    public void Sub_R(byte reg)
    {
        var subtemp = Regs.A - reg;
        var lookup = (byte)((Regs.A & 0x88) >> 3 | (reg & 0x88) >> 2 | (subtemp & 0x88) >> 1);
        Regs.A = (byte)subtemp;
        Regs.F = (byte)(((subtemp & 0x100) > 0 ? BitFCarry : 0) | BitFNeg | _halfcarrySub[lookup & 0x07] |
                        _overflowSub[lookup >> 4] | _sz53[Regs.A]);
    }

    //8 bit subtract from accumulator with carry (SBC A, r)
    public void Sbc_R(byte reg)
    {
        var sbctemp = Regs.A - reg - (Regs.F & BitFCarry);
        var lookup = (byte)((Regs.A & 0x88) >> 3 | (reg & 0x88) >> 2 | (sbctemp & 0x88) >> 1);
        Regs.A = (byte)sbctemp;
        Regs.F = (byte)(((sbctemp & 0x100) > 0 ? BitFCarry : 0) | BitFNeg | _halfcarrySub[lookup & 0x07] |
                        _overflowSub[lookup >> 4] | _sz53[Regs.A]);
    }

    //16 bit subtract from regs.HL with carry
    public void Sbc_RR(ushort reg)
    {
        var sub16Temp = Regs.Hl - reg - (Regs.F & BitFCarry);
        var lookup = (byte)((Regs.Hl & 0x8800) >> 11 | (reg & 0x8800) >> 10 | (sub16Temp & 0x8800) >> 9);
        Regs.Hl = (ushort)sub16Temp;
        Regs.F = (byte)(((sub16Temp & 0x10000) > 0 ? BitFCarry : 0) | BitFNeg | _overflowSub[lookup >> 4] |
                        Regs.H & (BitF3 | BitF5 | BitFSign) | _halfcarrySub[lookup & 0x07] | (Regs.Hl > 0 ? 0 : BitFZero));
    }

    //Comparison with accumulator
    public void Cp_R(byte reg)
    {
        var cptemp = Regs.A - reg;
        var lookup = (byte)((Regs.A & 0x88) >> 3 | (reg & 0x88) >> 2 | (cptemp & 0x88) >> 1);
        Regs.F = (byte)(((cptemp & 0x100) > 0 ? BitFCarry : cptemp > 0 ? 0 : BitFZero) | BitFNeg |
                        _halfcarrySub[lookup & 0x07] | _overflowSub[lookup >> 4] | reg & (BitF3 | BitF5) | cptemp & BitFSign);
    }

    //AND with accumulator
    public void And_R(byte reg)
    {
        Regs.A &= reg;
        Regs.F = (byte)(BitFHalf | _sz53P[Regs.A]);

        //For ROM TRAP
        if ((reg & ~96) == 0 && reg != 96)
            And32Or64 = true;
    }

    //XOR with accumulator
    public void Xor_R(byte reg)
    {
        Regs.A = (byte)(Regs.A ^ reg);
        Regs.F = _sz53P[Regs.A];
    }

    //OR with accumulator
    public void Or_R(byte reg)
    {
        Regs.A |= reg;
        Regs.F = _sz53P[Regs.A];
    }

    //Rotate left with carry register (RLC r)
    public byte Rlc_R(byte reg)
    {
        reg = (byte)(reg << 1 | reg >> 7);
        Regs.F = (byte)(reg & BitFCarry | _sz53P[reg]);
        return reg;
    }

    //Rotate right with carry register (RLC r)
    public byte Rrc_R(byte reg)
    {
        Regs.F = (byte)(reg & BitFCarry);
        reg = (byte)(reg >> 1 | reg << 7);
        Regs.F |= _sz53P[reg];
        return reg;
    }

    //Rotate left register (RL r)
    public byte Rl_R(byte reg)
    {
        var rltemp = reg;
        reg = (byte)(reg << 1 | Regs.F & BitFCarry);
        Regs.F = (byte)(rltemp >> 7 | _sz53P[reg]);
        return reg;
    }

    //Rotate right register (RL r)
    public byte Rr_R(byte reg)
    {
        var rrtemp = reg;
        reg = (byte)(reg >> 1 | Regs.F << 7);
        Regs.F = (byte)(rrtemp & BitFCarry | _sz53P[reg]);
        return reg;
    }

    //Shift left arithmetic register (SLA r)
    public byte Sla_R(byte reg)
    {
        Regs.F = (byte)(reg >> 7);
        reg = (byte)(reg << 1);
        Regs.F |= _sz53P[reg];
        return reg;
    }

    //Shift right arithmetic register (SRA r)
    public byte Sra_R(byte reg)
    {
        Regs.F = (byte)(reg & BitFCarry);
        reg = (byte)(reg & 0x80 | reg >> 1);
        Regs.F |= _sz53P[reg];
        return reg;
    }

    //Shift left logical register (SLL r)
    public byte Sll_R(byte reg)
    {
        Regs.F = (byte)(reg >> 7);
        reg = (byte)(reg << 1 | 0x01);
        Regs.F |= _sz53P[reg];
        return reg;
    }

    //Shift right logical register (SRL r)
    public byte Srl_R(byte reg)
    {
        Regs.F = (byte)(reg & BitFCarry);
        reg = (byte)(reg >> 1);
        Regs.F |= _sz53P[reg];
        return reg;
    }

    //Bit test operation (BIT b, r)
    public void Bit_R(int b, byte val)
    {
        Regs.F = (byte)(Regs.F & BitFCarry | BitFHalf | val & (BitF3 | BitF5));
        if (!((val & 0x01 << b) > 0)) Regs.F |= BitFParity | BitFZero;
        if (b == 7 && (val & 0x80) > 0) Regs.F |= BitFSign;
    }

    public void Bit_MemPtr(int b, byte val)
    {
        Regs.F = (byte)(Regs.F & BitFCarry | BitFHalf | Regs.MemPtr >> 8 & (BitF3 | BitF5));
        if (!((val & 0x01 << b) > 0)) Regs.F |= BitFParity | BitFZero;
        if (b == 7 && (val & 0x80) > 0) Regs.F |= BitFSign;
    }

    //Reset bit operation (RES b, r)
    public byte Res_R(int b, byte reg)
    {
        reg = (byte)(reg & ~(1 << b));
        return reg;
    }

    //Set bit operation (SET b, r)
    public byte Set_R(int b, byte reg)
    {
        reg = (byte)(reg | 1 << b);
        return reg;
    }

    //Decimal Adjust Accumulator (DAA)
    public void Daa()
    {
        var ans = Regs.A;
        byte incr = 0;
        var carry = (Regs.F & BitFCarry) != 0;

        if ((Regs.F & BitFHalf) != 0 || (ans & 0x0f) > 0x09)
        {
            incr |= 0x06;
        }

        if (carry || ans > 0x9f || ans > 0x8f && (ans & 0x0f) > 0x09)
        {
            incr |= 0x60;
        }

        if (ans > 0x99)
        {
            carry = true;
        }

        if ((Regs.F & BitFNeg) != 0)
        {
            Sub_R(incr);
        }
        else
        {
            Add_R(incr);
        }

        ans = Regs.A;

        SetCarry(carry);
        SetParity(_parity[ans]);
    }

    //Returns parity of a number (true if there are even numbers of 1, false otherwise)
    //Superseded by the table method.
    public bool GetParity(byte val)
    {
        var even = false;
        var runningCounter = 0;
        for (var count = 0; count < 8; count++)
        {
            if ((val & 0x80) != 0)
                runningCounter++;
            val <<= 1;
        }

        if (runningCounter % 2 == 0)
            even = true;

        return even;
    }

    public int GetDisplacement(byte val)
    {
        var res = (128 ^ val) - 128;
        return res;
    }

    public byte In_BC()
    {
        var result = In(Regs.Bc);
        Regs.F = (byte)(Regs.F & BitFCarry | _sz53P[result]);
        return result;
    }

    //The stack is pushed in low byte, high byte form
    public void PushStack(ushort val)
    {
        Regs.Sp -= 2;
        PokeByte((ushort)(Regs.Sp + 1), (byte)(val >> 8));
        PokeByte(Regs.Sp, (byte)(val & 0xff));
    }

    public ushort PopStack()
    {
        var val = (ushort)(PeekByte(Regs.Sp) | PeekByte((ushort)(Regs.Sp + 1)) << 8);
        Regs.Sp += 2;
        return val;
    }

    public void Step()
    {
        var opcode = FetchInstruction();
        Regs.ModifiedF = false;
        Execute(opcode);
        Regs.Q = (byte)((Regs.ModifiedF ? 0 : Regs.F) & (BitF3 | BitF5));
    }

    //Executes a single opcode
    public void Execute(int opcode)
    {
        if (IsHalted)
            return;
        //disp = 0;
        //Massive switch-case to decode the instructions!
        switch (opcode)
        {

            #region NOP

            case 0x00: //NOP
                break;

            #endregion NOP

            #region 16 bit load operations (LD rr, nn)

            // LD rr, nn (excluding DD prefix)
            case 0x01: //LD regs.BC, nn
                Regs.Bc = PeekWord(Regs.Pc);
                Regs.Pc += 2;
                break;

            case 0x11: //LD regs.DE, nn
                Regs.De = PeekWord(Regs.Pc);
                Regs.Pc += 2;
                break;

            case 0x21: //LD regs.HL, nn
                Regs.Hl = PeekWord(Regs.Pc);
                Regs.Pc += 2;
                break;

            case 0x2A: //LD regs.HL, (nn)
            {
                var w = PeekWord(Regs.Pc);
                Regs.Hl = PeekWord(w);
                Regs.Pc += 2;
                Regs.MemPtr = (ushort)(w + 1);
                break;
            }
            case 0x31: //LD regs.SP, nn
                Regs.Sp = PeekWord(Regs.Pc);
                Regs.Pc += 2;
                break;

            case 0xF9: //LD regs.SP, regs.HL
                Contend(Regs.Ir, 1, 2);
                Regs.Sp = Regs.Hl;
                break;

            #endregion

            #region 16 bit increments (INC rr)

            // INC rr
            case 0x03: //INC regs.BC
                Contend(Regs.Ir, 1, 2);
                Regs.Bc++;
                break;

            case 0x13: //INC regs.DE
                Contend(Regs.Ir, 1, 2);
                Regs.De++;
                break;

            case 0x23: //INC regs.HL
                Contend(Regs.Ir, 1, 2);
                Regs.Hl++;
                break;

            case 0x33: //INC regs.SP
                Contend(Regs.Ir, 1, 2);
                Regs.Sp++;
                break;

            #endregion INC rr

            #region 8 bit increments (INC r)

            // INC r + INC (regs.HL)
            case 0x04: //INC B
                Regs.B = Inc(Regs.B);
                break;

            case 0x0C: //INC C
                Regs.C = Inc(Regs.C);
                break;

            case 0x14: //INC D
                Regs.D = Inc(Regs.D);
                break;

            case 0x1C: //INC E
                Regs.E = Inc(Regs.E);
                break;

            case 0x24: //INC H
                Regs.H = Inc(Regs.H);
                break;

            case 0x2C: //INC L
                Regs.L = Inc(Regs.L);
                break;

            case 0x34: //INC (regs.HL)
                _val = PeekByte(Regs.Hl);
                _val = Inc(_val);
                Contend(Regs.Hl, 1, 1);
                PokeByte(Regs.Hl, _val);
                break;

            case 0x3C: //INC A
                Regs.A = Inc(Regs.A);
                break;

            #endregion

            #region 8 bit decrement (DEC r)

            // DEC r + DEC (regs.HL)
            case 0x05: //DEC B
                Regs.B = Dec(Regs.B);
                break;

            case 0x0D: //DEC C
                Regs.C = Dec(Regs.C);
                break;

            case 0x15: //DEC D
                Regs.D = Dec(Regs.D);
                break;

            case 0x1D: //DEC E
                Regs.E = Dec(Regs.E);
                break;

            case 0x25: //DEC H
                Regs.H = Dec(Regs.H);
                break;

            case 0x2D: //DEC L
                Regs.L = Dec(Regs.L);
                break;

            case 0x35: //DEC (regs.HL)
                //val = PeekByte(regs.HL);
                _val = Dec(PeekByte(Regs.Hl));
                Contend(Regs.Hl, 1, 1);
                PokeByte(Regs.Hl, _val);
                break;

            case 0x3D: //DEC A
                Regs.A = Dec(Regs.A);

                TapeEdgeDecA?.Invoke();
                break;

            #endregion

            #region 16 bit decrements

            // DEC rr
            case 0x0B: //DEC regs.BC
                Contend(Regs.Ir, 1, 2);
                Regs.Bc--;
                break;

            case 0x1B: //DEC regs.DE
                Contend(Regs.Ir, 1, 2);
                Regs.De--;
                break;

            case 0x2B: //DEC regs.HL
                Contend(Regs.Ir, 1, 2);
                Regs.Hl--;
                break;

            case 0x3B: //DEC regs.SP
                Contend(Regs.Ir, 1, 2);
                Regs.Sp--;
                break;

            #endregion

            #region Immediate load operations (LD (nn), r)

            // LD (rr), r + LD (nn), regs.HL  + LD (nn), A
            case 0x02: //LD (regs.BC), A
                PokeByte(Regs.Bc, Regs.A);
                Regs.MemPtr = (ushort)(Regs.Bc + 1 & 0xff | Regs.A << 8);
                break;

            case 0x12: //LD (regs.DE), A
                PokeByte(Regs.De, Regs.A);
                Regs.MemPtr = (ushort)(Regs.De + 1 & 0xff | Regs.A << 8);
                break;

            case 0x22: //LD (nn), regs.HL
                _addr = PeekWord(Regs.Pc);

                PokeWord(_addr, Regs.Hl);
                Regs.MemPtr = (ushort)(_addr + 1);
                Regs.Pc += 2;
                break;

            case 0x32: //LD (nn), A
                _addr = PeekWord(Regs.Pc);

                PokeByte(_addr, Regs.A);
                Regs.MemPtr = (ushort)(_addr + 1 & 0xff | Regs.A << 8);
                Regs.Pc += 2;
                break;

            case 0x36: //LD (regs.HL), n
                _val = PeekByte(Regs.Pc);

                PokeByte(Regs.Hl, _val);
                Regs.Pc += 1;
                break;

            #endregion

            #region Indirect load operations (LD r, r)

            // LD r, r
            case 0x06: //LD B, n
                Regs.B = PeekByte(Regs.Pc);

                Regs.Pc += 1;
                break;

            case 0x0A: //LD A, (regs.BC)
                Regs.A = PeekByte(Regs.Bc);
                Regs.MemPtr = (ushort)(Regs.Bc + 1);

                break;

            case 0x0E: //LD C, n
                Regs.C = PeekByte(Regs.Pc);

                Regs.Pc += 1;
                break;

            case 0x16: //LD D,n
                Regs.D = PeekByte(Regs.Pc);

                Regs.Pc += 1;
                break;

            case 0x1A: //LD A,(regs.DE)
                Regs.A = PeekByte(Regs.De);
                Regs.MemPtr = (ushort)(Regs.De + 1);
                break;

            case 0x1E: //LD E,n
                Regs.E = PeekByte(Regs.Pc);

                Regs.Pc += 1;
                break;

            case 0x26: //LD H,n
                Regs.H = PeekByte(Regs.Pc);

                Regs.Pc += 1;
                break;

            case 0x2E: //LD L,n
                Regs.L = PeekByte(Regs.Pc);

                Regs.Pc += 1;
                break;

            case 0x3A: //LD A,(nn)
                _addr = PeekWord(Regs.Pc);
                Regs.MemPtr = (ushort)(_addr + 1);
                Regs.A = PeekByte(_addr);
                Regs.Pc += 2;
                break;

            case 0x3E: //LD A,n
                Regs.A = PeekByte(Regs.Pc);

                Regs.Pc += 1;
                break;

            case 0x40: //LD B,B
                //regs.B = regs.B;
                break;

            case 0x41: //LD B,C
                Regs.B = Regs.C;
                break;

            case 0x42: //LD B,D
                Regs.B = Regs.D;
                break;

            case 0x43: //LD B,E
                Regs.B = Regs.E;
                break;

            case 0x44: //LD B,H
                Regs.B = Regs.H;
                break;

            case 0x45: //LD B,L
                Regs.B = Regs.L;
                break;

            case 0x46: //LD B,(regs.HL)
                Regs.B = PeekByte(Regs.Hl);
                break;

            case 0x47: //LD B,A
                Regs.B = Regs.A;
                break;

            case 0x48: //LD C,B
                Regs.C = Regs.B;
                break;

            case 0x49: //LD C,C
                //C = C;
                break;

            case 0x4A: //LD C,D
                Regs.C = Regs.D;
                break;

            case 0x4B: //LD C,E
                Regs.C = Regs.E;
                break;

            case 0x4C: //LD C,H
                Regs.C = Regs.H;
                break;

            case 0x4D: //LD C,L
                Regs.C = Regs.L;
                break;

            case 0x4E: //LD C, (regs.HL)
                Regs.C = PeekByte(Regs.Hl);
                break;

            case 0x4F: //LD C,A
                Regs.C = Regs.A;
                break;

            case 0x50: //LD D,B
                Regs.D = Regs.B;
                break;

            case 0x51: //LD D,C
                Regs.D = Regs.C;
                break;

            case 0x52: //LD D,D
                //regs.D = D;
                break;

            case 0x53: //LD D,E
                Regs.D = Regs.E;
                break;

            case 0x54: //LD D,H
                Regs.D = Regs.H;
                break;

            case 0x55: //LD D,L
                Regs.D = Regs.L;
                break;

            case 0x56: //LD D,(regs.HL)
                Regs.D = PeekByte(Regs.Hl);
                break;

            case 0x57: //LD D,A
                Regs.D = Regs.A;
                break;

            case 0x58: //LD E,B
                Regs.E = Regs.B;
                break;

            case 0x59: //LD E,C
                Regs.E = Regs.C;
                break;

            case 0x5A: //LD E,D
                Regs.E = Regs.D;
                break;

            case 0x5B: //LD E,E
                //regs.E = regs.E;
                break;

            case 0x5C: //LD E,H
                Regs.E = Regs.H;
                break;

            case 0x5D: //LD E,L
                Regs.E = Regs.L;
                break;

            case 0x5E: //LD E,(regs.HL)
                Regs.E = PeekByte(Regs.Hl);
                break;

            case 0x5F: //LD E,A
                Regs.E = Regs.A;
                break;

            case 0x60: //LD H,B
                Regs.H = Regs.B;
                break;

            case 0x61: //LD H,C
                Regs.H = Regs.C;
                break;

            case 0x62: //LD H,D
                Regs.H = Regs.D;
                break;

            case 0x63: //LD H,E
                Regs.H = Regs.E;
                break;

            case 0x64: //LD H,H
                //regs.H = H;
                break;

            case 0x65: //LD H,L
                Regs.H = Regs.L;
                break;

            case 0x66: //LD H,(regs.HL)
                Regs.H = PeekByte(Regs.Hl);
                break;

            case 0x67: //LD H,A
                Regs.H = Regs.A;
                break;

            case 0x68: //LD L,B
                Regs.L = Regs.B;
                break;

            case 0x69: //LD L,C
                Regs.L = Regs.C;
                break;

            case 0x6A: //LD L,D
                Regs.L = Regs.D;
                break;

            case 0x6B: //LD L,E
                Regs.L = Regs.E;
                break;

            case 0x6C: //LD L,H
                Regs.L = Regs.H;
                break;

            case 0x6D: //LD L,L
                //regs.L = regs.L;
                break;

            case 0x6E: //LD L,(regs.HL)
                Regs.L = PeekByte(Regs.Hl);
                break;

            case 0x6F: //LD L,A
                Regs.L = Regs.A;
                break;

            case 0x70: //LD (regs.HL),B
                PokeByte(Regs.Hl, Regs.B);
                break;

            case 0x71: //LD (regs.HL),C
                PokeByte(Regs.Hl, Regs.C);
                break;

            case 0x72: //LD (regs.HL),D
                PokeByte(Regs.Hl, Regs.D);
                break;

            case 0x73: //LD (regs.HL),E
                PokeByte(Regs.Hl, Regs.E);
                break;

            case 0x74: //LD (regs.HL),H
                PokeByte(Regs.Hl, Regs.H);
                break;

            case 0x75: //LD (regs.HL),L
                PokeByte(Regs.Hl, Regs.L);
                break;

            case 0x77: //LD (regs.HL),A
                PokeByte(Regs.Hl, Regs.A);
                break;

            case 0x78: //LD A,B
                Regs.A = Regs.B;
                break;

            case 0x79: //LD A,C
                Regs.A = Regs.C;
                break;

            case 0x7A: //LD A,D
                Regs.A = Regs.D;
                break;

            case 0x7B: //LD A,E
                Regs.A = Regs.E;
                break;

            case 0x7C: //LD A,H
                Regs.A = Regs.H;
                break;

            case 0x7D: //LD A,L
                Regs.A = Regs.L;
                break;

            case 0x7E: //LD A,(regs.HL)
                Regs.A = PeekByte(Regs.Hl);
                break;

            case 0x7F: //LD A,A
                //regs.A = regs.A;
                break;

            #endregion

            #region Rotates on Accumulator

            // Accumulator Rotates
            case 0x07: //RLCA
                var ac = (Regs.A & BitFSign) != 0; //save the msb bit

                if (ac)
                {
                    Regs.A = (byte)(Regs.A << 1 | BitFCarry);
                }
                else
                {
                    Regs.A <<= 1;
                }
                SetF3((Regs.A & BitF3) != 0);
                SetF5((Regs.A & BitF5) != 0);
                SetCarry(ac);
                SetHalf(false);
                SetNeg(false);
                break;

            case 0x0F: //RRCA

                ac = (Regs.A & BitFCarry) != 0; //save the lsb bit

                if (ac)
                {
                    Regs.A = (byte)(Regs.A >> 1 | BitFSign);
                }
                else
                {
                    Regs.A >>= 1;
                }

                SetF3((Regs.A & BitF3) != 0);
                SetF5((Regs.A & BitF5) != 0);
                SetCarry(ac);
                SetHalf(false);
                SetNeg(false);
                break;

            case 0x17: //RLA
                ac = (Regs.A & BitFSign) != 0;

                var msb = Regs.F & BitFCarry;

                if (msb != 0)
                {
                    Regs.A = (byte)(Regs.A << 1 | BitFCarry);
                }
                else
                {
                    Regs.A <<= 1;
                }
                SetF3((Regs.A & BitF3) != 0);
                SetF5((Regs.A & BitF5) != 0);
                SetCarry(ac);
                SetHalf(false);
                SetNeg(false);
                break;

            case 0x1F: //RRA
                ac = (Regs.A & BitFCarry) != 0; //save the lsb bit
                var lsb = Regs.F & BitFCarry;

                if (lsb != 0)
                {
                    Regs.A = (byte)(Regs.A >> 1 | BitFSign);
                }
                else
                {
                    Regs.A >>= 1;
                }
                SetF3((Regs.A & BitF3) != 0);
                SetF5((Regs.A & BitF5) != 0);
                SetCarry(ac);
                SetHalf(false);
                SetNeg(false);
                break;

            #endregion

            #region Exchange operations (EX)

            // Exchange operations
            case 0x08: //EX regs.AF, regs.AF'
                ex_af_af();
                Regs.ModifiedF = false;
                break;

            case 0xD9: //EXX
                Exx();
                break;

            case 0xE3: //EX (regs.SP), regs.HL
                //int temp = regs.HL;
                _addr = PeekWord(Regs.Sp);
                Contend(Regs.Sp + 1, 1, 1);
                PokeByte((ushort)(Regs.Sp + 1), Regs.H);
                PokeByte(Regs.Sp, Regs.L);
                Contend(Regs.Sp, 1, 2);
                Regs.Hl = _addr;
                Regs.MemPtr = Regs.Hl;
                break;

            case 0xEB: //EX regs.DE, regs.HL
                var temp = Regs.De;
                Regs.De = Regs.Hl;
                Regs.Hl = temp;
                break;

            #endregion

            #region 16 bit addition to Regs.Hl (Add Regs.Hl, rr)

            // Add regs.HL, rr
            case 0x09: //ADD regs.HL, regs.BC
                Contend(Regs.Ir, 1, 7);

                Regs.MemPtr = (ushort)(Regs.Hl + 1);
                Regs.Hl = Add_RR(Regs.Hl, Regs.Bc);

                break;

            case 0x19: //ADD regs.HL, regs.DE
                Contend(Regs.Ir, 1, 7);
                Regs.MemPtr = (ushort)(Regs.Hl + 1);
                Regs.Hl = Add_RR(Regs.Hl, Regs.De);

                break;

            case 0x29: //ADD regs.HL, regs.HL
                Contend(Regs.Ir, 1, 7);
                Regs.MemPtr = (ushort)(Regs.Hl + 1);
                Regs.Hl = Add_RR(Regs.Hl, Regs.Hl);
                break;

            case 0x39: //ADD regs.HL, regs.SP
                Contend(Regs.Ir, 1, 7);
                Regs.MemPtr = (ushort)(Regs.Hl + 1);
                Regs.Hl = Add_RR(Regs.Hl, Regs.Sp);
                break;

            #endregion

            #region 8 bit addition to accumulator (Add r, r)

            // * ADD r, r *
            case 0x80: //ADD A,B
                Add_R(Regs.B);
                break;

            case 0x81: //ADD A,C
                Add_R(Regs.C);
                break;

            case 0x82: //ADD A,D
                Add_R(Regs.D);
                break;

            case 0x83: //ADD A,E
                Add_R(Regs.E);
                break;

            case 0x84: //ADD A,H
                Add_R(Regs.H);
                break;

            case 0x85: //ADD A,L
                Add_R(Regs.L);
                break;

            case 0x86: //ADD A, (regs.HL)
                Add_R(PeekByte(Regs.Hl));
                break;

            case 0x87: //ADD A, A
                Add_R(Regs.A);
                break;

            case 0xC6: //ADD A, n
            {
                var b = PeekByte(Regs.Pc);
                Add_R(b);
                Regs.Pc++;
                break;
            }

            #endregion

            #region Add to accumulator with _carry (Adc A, r)

            // Adc a, r
            case 0x88: //ADC A,B
                Adc_R(Regs.B);
                break;

            case 0x89: //ADC A,C
                Adc_R(Regs.C);
                break;

            case 0x8A: //ADC A,D
                Adc_R(Regs.D);
                break;

            case 0x8B: //ADC A,E
                Adc_R(Regs.E);
                break;

            case 0x8C: //ADC A,H
                Adc_R(Regs.H);
                break;

            case 0x8D: //ADC A,L
                Adc_R(Regs.L);
                break;

            case 0x8E: //ADC A,(regs.HL)
                Adc_R(PeekByte(Regs.Hl));
                break;

            case 0x8F: //ADC A,A
                Adc_R(Regs.A);
                break;

            case 0xCE: //ADC A, n
            {
                var b = PeekByte(Regs.Pc);
                Adc_R(b);
                Regs.Pc += 1;
                break;
            }

            #endregion

            #region 8 bit subtraction from accumulator(SUB r)

            case 0x90: //SUB B
                Sub_R(Regs.B);
                break;

            case 0x91: //SUB C
                Sub_R(Regs.C);
                break;

            case 0x92: //SUB D
                Sub_R(Regs.D);
                break;

            case 0x93: //SUB E
                Sub_R(Regs.E);
                break;

            case 0x94: //SUB H
                Sub_R(Regs.H);
                break;

            case 0x95: //SUB L
                Sub_R(Regs.L);
                break;

            case 0x96: //SUB (regs.HL)
                Sub_R(PeekByte(Regs.Hl));
                break;

            case 0x97: //SUB A
                Sub_R(Regs.A);
                break;

            case 0xD6: //SUB n
            {
                var b = PeekByte(Regs.Pc);
                Sub_R(b);
                Regs.Pc += 1;
                break;
            }

            #endregion

            #region 8 bit subtraction from accumulator with _carry(SBC A, r)

            case 0x98: //SBC A, B
                Sbc_R(Regs.B);
                break;

            case 0x99: //SBC A, C
                Sbc_R(Regs.C);
                break;

            case 0x9A: //SBC A, D
                Sbc_R(Regs.D);
                break;

            case 0x9B: //SBC A, E
                Sbc_R(Regs.E);
                break;

            case 0x9C: //SBC A, H
                Sbc_R(Regs.H);
                break;

            case 0x9D: //SBC A, L
                Sbc_R(Regs.L);
                break;

            case 0x9E: //SBC A, (regs.HL)
                Sbc_R(PeekByte(Regs.Hl));
                break;

            case 0x9F: //SBC A, A
                Sbc_R(Regs.A);
                break;

            case 0xDE: //SBC A, n
            {
                var b = PeekByte(Regs.Pc);
                Sbc_R(b);
                Regs.Pc += 1;
                break;
            }

            #endregion

            #region Relative Jumps (JR / DJNZ)

            // * Relative Jumps *
            case 0x10: //DJNZ n
                Contend(Regs.Ir, 1, 1);
                _disp = GetDisplacement(PeekByte(Regs.Pc));
                Regs.B--;
                if (Regs.B != 0)
                {
                    Contend(Regs.Pc, 1, 5);
                    Regs.Pc = (ushort)(Regs.Pc + _disp);
                    Regs.MemPtr = (ushort)(Regs.Pc + 1);
                }
                Regs.Pc++;

                break;

            case 0x18: //JR n
                _disp = GetDisplacement(PeekByte(Regs.Pc));
                Contend(Regs.Pc, 1, 5);
                Regs.Pc = (ushort)(Regs.Pc + _disp);
                Regs.Pc++;
                Regs.MemPtr = Regs.Pc;
                break;

            case 0x20: //JRNZ n
                _disp = GetDisplacement(PeekByte(Regs.Pc));
                if ((Regs.F & BitFZero) == 0)
                {
                    Contend(Regs.Pc, 1, 5);
                    Regs.Pc = (ushort)(Regs.Pc + _disp);
                    Regs.MemPtr = (ushort)(Regs.Pc + 1);
                }
                Regs.Pc++;
                break;

            case 0x28: //JRZ n
                _disp = GetDisplacement(PeekByte(Regs.Pc));

                if ((Regs.F & BitFZero) != 0)
                {
                    Contend(Regs.Pc, 1, 5);
                    Regs.Pc = (ushort)(Regs.Pc + _disp);
                    Regs.MemPtr = (ushort)(Regs.Pc + 1);
                }
                Regs.Pc++;
                break;

            case 0x30: //JRNC n
                _disp = GetDisplacement(PeekByte(Regs.Pc));

                if ((Regs.F & BitFCarry) == 0)
                {
                    Contend(Regs.Pc, 1, 5);
                    Regs.Pc = (ushort)(Regs.Pc + _disp);
                    Regs.MemPtr = (ushort)(Regs.Pc + 1);
                }
                Regs.Pc++;
                break;

            case 0x38: //JRC n
                _disp = GetDisplacement(PeekByte(Regs.Pc));

                if ((Regs.F & BitFCarry) != 0)
                {
                    Contend(Regs.Pc, 1, 5);
                    Regs.Pc = (ushort)(Regs.Pc + _disp);
                    Regs.MemPtr = (ushort)(Regs.Pc + 1);
                }
                Regs.Pc++;
                break;

            #endregion

            #region Direct jumps (JP)

            // * Direct jumps *
            case 0xC2: //JPNZ nn
                _disp = PeekWord(Regs.Pc);
                if ((Regs.F & BitFZero) == 0)
                {
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                Regs.MemPtr = (ushort)_disp;
                break;

            case 0xC3: //JP nn
                _disp = PeekWord(Regs.Pc);
                Regs.Pc = (ushort)_disp;
                Regs.MemPtr = (ushort)_disp;
                break;

            case 0xCA: //JPZ nn
                _disp = PeekWord(Regs.Pc);
                if ((Regs.F & BitFZero) != 0)
                {
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                Regs.MemPtr = (ushort)_disp;
                break;

            case 0xD2: //JPNC nn
                _disp = PeekWord(Regs.Pc);
                if ((Regs.F & BitFCarry) == 0)
                {
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                Regs.MemPtr = (ushort)_disp;
                break;

            case 0xDA: //JPC nn
                _disp = PeekWord(Regs.Pc);
                if ((Regs.F & BitFCarry) != 0)
                {
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                Regs.MemPtr = (ushort)_disp;
                break;

            case 0xE2: //JP PO nn
                _disp = PeekWord(Regs.Pc);
                if ((Regs.F & BitFParity) == 0)
                {
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                Regs.MemPtr = (ushort)_disp;
                break;

            case 0xE9: //JP (regs.HL)
                //regs.PC = PeekWord(regs.HL);
                Regs.Pc = Regs.Hl;
                //  regs.MemPtr = regs.PC;
                break;

            case 0xEA: //JP PE nn
                _disp = PeekWord(Regs.Pc);
                if ((Regs.F & BitFParity) != 0)
                {
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                Regs.MemPtr = (ushort)_disp;
                break;

            case 0xF2: //JP P nn
                _disp = PeekWord(Regs.Pc);
                if ((Regs.F & BitFSign) == 0)
                {
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                Regs.MemPtr = (ushort)_disp;
                break;

            case 0xFA: //JP M nn
                _disp = PeekWord(Regs.Pc);
                if ((Regs.F & BitFSign) != 0)
                {
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                Regs.MemPtr = (ushort)_disp;
                break;

            #endregion

            #region Compare instructions (CP)

            // * Compare instructions
            case 0xB8: //CP B
                Cp_R(Regs.B);
                break;

            case 0xB9: //CP C
                Cp_R(Regs.C);
                break;

            case 0xBA: //CP D
                Cp_R(Regs.D);
                break;

            case 0xBB: //CP E
                Cp_R(Regs.E);
                break;

            case 0xBC: //CP H
                Cp_R(Regs.H);
                break;

            case 0xBD: //CP L
                Cp_R(Regs.L);
                break;

            case 0xBE: //CP (regs.HL)
                _val = PeekByte(Regs.Hl);
                Cp_R(_val);
                break;

            case 0xBF: //CP A
                Cp_R(Regs.A);
                TapeEdgeCpA?.Invoke();
                //Tape trap
                //if(tape_readToPlay && !tapeTrapsDisabled)
                //    if(regs.PC == 0x56b)
                //        FlashLoadTape();
                break;

            case 0xFE: //CP n
            {
                var b = PeekByte(Regs.Pc);
                Cp_R(b);
                Regs.Pc += 1;
                break;
            }

            #endregion

            #region Carry Flag operations

            // * Carry Flag operations *
            case 0x37: //SCF
            {
                //Undocumented SCF behaviour:
                //https://worldofspectrum.org/forums/discussion/41704/scf-ccf-flags-new-discovery/p1

                Regs.F = (byte)(Regs.F & (BitFParity | BitFZero | BitFSign)
                                | Regs.Q | Regs.A & (BitF3 | BitF5) | BitFCarry);
            }
                break;

            case 0x3F: //CCF
            {
                //Undocumented CCF behaviour:

                Regs.F = (byte)(Regs.F & (BitFParity | BitFZero | BitFSign)
                                | ((Regs.F & BitFCarry) != 0 ? BitFHalf : BitFCarry)
                                | Regs.Q | Regs.A & (BitF3 | BitF5));
            }
                break;

            #endregion

            #region Bitwise AND (AND r)

            case 0xA0: //AND B
                And_R(Regs.B);
                break;

            case 0xA1: //AND C
                And_R(Regs.C);
                break;

            case 0xA2: //AND D
                And_R(Regs.D);
                break;

            case 0xA3: //AND E
                And_R(Regs.E);
                break;

            case 0xA4: //AND H
                And_R(Regs.H);
                break;

            case 0xA5: //AND L
                And_R(Regs.L);
                break;

            case 0xA6: //AND (regs.HL)
                And_R(PeekByte(Regs.Hl));
                break;

            case 0xA7: //AND A
                And_R(Regs.A);
                break;

            case 0xE6: //AND n
            {
                var b = PeekByte(Regs.Pc);
                And_R(b);

                Regs.Pc++;
                break;
            }

            #endregion

            #region Bitwise XOR (XOR r)

            case 0xA8: //XOR B
                Xor_R(Regs.B);
                break;

            case 0xA9: //XOR C
                Xor_R(Regs.C);
                break;

            case 0xAA: //XOR D
                Xor_R(Regs.D);
                break;

            case 0xAB: //XOR E
                Xor_R(Regs.E);
                break;

            case 0xAC: //XOR H
                Xor_R(Regs.H);
                break;

            case 0xAD: //XOR L
                Xor_R(Regs.L);
                break;

            case 0xAE: //XOR (regs.HL)
                Xor_R(PeekByte(Regs.Hl));
                break;

            case 0xAF: //XOR A
                Xor_R(Regs.A);
                break;

            case 0xEE: //XOR n
            {
                var b = PeekByte(Regs.Pc);
                Xor_R(b);
                Regs.Pc++;
                break;
            }

            #endregion

            #region Bitwise OR (OR r)

            case 0xB0: //OR B
                Or_R(Regs.B);
                break;

            case 0xB1: //OR C
                Or_R(Regs.C);
                break;

            case 0xB2: //OR D
                Or_R(Regs.D);
                break;

            case 0xB3: //OR E
                Or_R(Regs.E);
                break;

            case 0xB4: //OR H
                Or_R(Regs.H);
                break;

            case 0xB5: //OR L
                Or_R(Regs.L);
                break;

            case 0xB6: //OR (regs.HL)
                Or_R(PeekByte(Regs.Hl));
                break;

            case 0xB7: //OR A
                Or_R(Regs.A);
                break;

            case 0xF6: //OR n
            {
                var b = PeekByte(Regs.Pc);
                Or_R(b);
                Regs.Pc++;
                break;
            }

            #endregion

            #region Return instructions

            case 0xC0: //RET NZ
                Contend(Regs.Ir, 1, 1);
                if ((Regs.F & BitFZero) == 0)
                {
                    Regs.Pc = PopStack();
                    Regs.MemPtr = Regs.Pc;
                }
                break;

            case 0xC8: //RET Z
                Contend(Regs.Ir, 1, 1);
                if ((Regs.F & BitFZero) != 0)
                {
                    Regs.Pc = PopStack();
                    Regs.MemPtr = Regs.Pc;
                }
                break;

            case 0xC9: //RET
                Regs.Pc = PopStack();
                Regs.MemPtr = Regs.Pc;
                break;

            case 0xD0: //RET NC
                Contend(Regs.Ir, 1, 1);
                if ((Regs.F & BitFCarry) == 0)
                {
                    Regs.Pc = PopStack();
                    Regs.MemPtr = Regs.Pc;
                }
                break;

            case 0xD8: //RET C
                Contend(Regs.Ir, 1, 1);
                if ((Regs.F & BitFCarry) != 0)
                {
                    Regs.Pc = PopStack();
                    Regs.MemPtr = Regs.Pc;
                }
                break;

            case 0xE0: //RET PO
                Contend(Regs.Ir, 1, 1);
                if ((Regs.F & BitFParity) == 0)
                {
                    Regs.Pc = PopStack();
                    Regs.MemPtr = Regs.Pc;
                }
                break;

            case 0xE8: //RET PE
                Contend(Regs.Ir, 1, 1);
                if ((Regs.F & BitFParity) != 0)
                {
                    Regs.Pc = PopStack();
                    Regs.MemPtr = Regs.Pc;
                }
                break;

            case 0xF0: //RET P
                Contend(Regs.Ir, 1, 1);
                if ((Regs.F & BitFSign) == 0)
                {
                    Regs.Pc = PopStack();
                    Regs.MemPtr = Regs.Pc;
                }
                break;

            case 0xF8: //RET M
                Contend(Regs.Ir, 1, 1);
                if ((Regs.F & BitFSign) != 0)
                {
                    Regs.Pc = PopStack();
                    Regs.MemPtr = Regs.Pc;
                }
                break;

            #endregion

            #region POP/PUSH instructions

            case 0xC1: //POP regs.BC
                Regs.Bc = PopStack();
                break;

            case 0xC5: //PUSH regs.BC
                Contend(Regs.Ir, 1, 1);
                PushStack(Regs.Bc);
                break;

            case 0xD1: //POP regs.DE

                Regs.De = PopStack();
                break;

            case 0xD5: //PUSH regs.DE
                Contend(Regs.Ir, 1, 1);
                PushStack(Regs.De);
                break;

            case 0xE1: //POP regs.HL
                Regs.Hl = PopStack();
                break;

            case 0xE5: //PUSH regs.HL
                Contend(Regs.Ir, 1, 1);
                PushStack(Regs.Hl);
                break;

            case 0xF1: //POP regs.AF
                Regs.Af = PopStack();
                Regs.ModifiedF = false;
                break;

            case 0xF5: //PUSH regs.AF
                Contend(Regs.Ir, 1, 1);
                PushStack(Regs.Af);
                break;

            #endregion

            #region CALL instructions

            case 0xC4: //CALL NZ, nn
                _disp = PeekWord(Regs.Pc);
                Regs.MemPtr = (ushort)_disp;
                if ((Regs.F & BitFZero) == 0)
                {
                    Contend(Regs.Pc + 1, 1, 1);
                    PushStack((ushort)(Regs.Pc + 2));
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                break;

            case 0xCC: //CALL Z, nn
                _disp = PeekWord(Regs.Pc);
                Regs.MemPtr = (ushort)_disp;
                if ((Regs.F & BitFZero) != 0)
                {
                    Contend(Regs.Pc + 1, 1, 1);
                    PushStack((ushort)(Regs.Pc + 2));
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                break;

            case 0xCD: //CALL nn
                _disp = PeekWord(Regs.Pc);
                Regs.MemPtr = (ushort)_disp;
                Contend(Regs.Pc + 1, 1, 1);
                PushStack((ushort)(Regs.Pc + 2));
                Regs.Pc = (ushort)_disp;
                break;

            case 0xD4: //CALL NC, nn
                _disp = PeekWord(Regs.Pc);
                Regs.MemPtr = (ushort)_disp;
                if ((Regs.F & BitFCarry) == 0)
                {
                    Contend(Regs.Pc + 1, 1, 1);
                    PushStack((ushort)(Regs.Pc + 2));
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                break;

            case 0xDC: //CALL C, nn
                _disp = PeekWord(Regs.Pc);
                Regs.MemPtr = (ushort)_disp;
                if ((Regs.F & BitFCarry) != 0)
                {
                    Contend(Regs.Pc + 1, 1, 1);
                    PushStack((ushort)(Regs.Pc + 2));
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                break;

            case 0xE4: //CALL PO, nn
                _disp = PeekWord(Regs.Pc);
                Regs.MemPtr = (ushort)_disp;
                if ((Regs.F & BitFParity) == 0)
                {
                    Contend(Regs.Pc + 1, 1, 1);
                    PushStack((ushort)(Regs.Pc + 2));
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                break;

            case 0xEC: //CALL PE, nn
                _disp = PeekWord(Regs.Pc);
                Regs.MemPtr = (ushort)_disp;
                if ((Regs.F & BitFParity) != 0)
                {
                    Contend(Regs.Pc + 1, 1, 1);
                    PushStack((ushort)(Regs.Pc + 2));
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                break;

            case 0xF4: //CALL P, nn
                _disp = PeekWord(Regs.Pc);
                Regs.MemPtr = (ushort)_disp;
                if ((Regs.F & BitFSign) == 0)
                {
                    Contend(Regs.Pc + 1, 1, 1);
                    PushStack((ushort)(Regs.Pc + 2));
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                break;

            case 0xFC: //CALL M, nn
                _disp = PeekWord(Regs.Pc);
                Regs.MemPtr = (ushort)_disp;
                if ((Regs.F & BitFSign) != 0)
                {
                    Contend(Regs.Pc + 1, 1, 1);
                    PushStack((ushort)(Regs.Pc + 2));
                    Regs.Pc = (ushort)_disp;
                }
                else
                {
                    Regs.Pc += 2;
                }
                break;

            #endregion

            #region Restart instructions (RST n)

            case 0xC7: //RST 0x00
                Contend(Regs.Ir, 1, 1);
                PushStack(Regs.Pc);
                Regs.Pc = 0x00;
                Regs.MemPtr = Regs.Pc;
                break;

            case 0xCF: //RST 0x08
                Contend(Regs.Ir, 1, 1);
                PushStack(Regs.Pc);
                Regs.Pc = 0x08;
                Regs.MemPtr = Regs.Pc;
                break;

            case 0xD7: //RST 0x10
                Contend(Regs.Ir, 1, 1);
                PushStack(Regs.Pc);
                Regs.Pc = 0x10;
                Regs.MemPtr = Regs.Pc;
                break;

            case 0xDF: //RST 0x18
                Contend(Regs.Ir, 1, 1);
                PushStack(Regs.Pc);
                Regs.Pc = 0x18;
                Regs.MemPtr = Regs.Pc;
                break;

            case 0xE7: //RST 0x20
                Contend(Regs.Ir, 1, 1);
                PushStack(Regs.Pc);
                Regs.Pc = 0x20;
                Regs.MemPtr = Regs.Pc;
                break;

            case 0xEF: //RST 0x28
                Contend(Regs.Ir, 1, 1);
                PushStack(Regs.Pc);
                Regs.Pc = 0x28;
                Regs.MemPtr = Regs.Pc;
                break;

            case 0xF7: //RST 0x30
                Contend(Regs.Ir, 1, 1);
                PushStack(Regs.Pc);
                Regs.Pc = 0x30;
                Regs.MemPtr = Regs.Pc;
                break;

            case 0xFF: //RST 0x38
                Contend(Regs.Ir, 1, 1);
                PushStack(Regs.Pc);
                Regs.Pc = 0x38;
                Regs.MemPtr = Regs.Pc;
                break;

            #endregion

            #region IN A, (n)

            case 0xDB: //IN A, (n)

                _disp = PeekByte(Regs.Pc);
                var port = (ushort)(Regs.A << 8 | _disp);

                //Tape Trap
                if ((_disp & 0x1) == 0 && And32Or64)
                    TapeEdgeDetection?.Invoke();

                Regs.MemPtr = (ushort)((Regs.A << 8) + _disp + 1);
                Regs.A = In(port);

                And32Or64 = false;
                Regs.Pc++;
                break;

            #endregion

            #region OUT (n), A

            case 0xD3: //OUT (n), A
                _disp = PeekByte(Regs.Pc);
                Out((ushort)(_disp | Regs.A << 8), Regs.A);
                Regs.MemPtr = (ushort)(_disp + 1 & 0xff | Regs.A << 8);
                Regs.Pc++;
                break;

            #endregion

            #region Decimal Adjust Accumulator (Daa)

            case 0x27: //DAA
                Daa();
                break;

            #endregion

            #region Complement (CPL)

            case 0x2f: //CPL
                Regs.A = (byte)(Regs.A ^ 0xff);
                SetF3((Regs.A & BitF3) != 0);
                SetF5((Regs.A & BitF5) != 0);
                SetNeg(true);
                SetHalf(true);
                break;

            #endregion

            #region Halt (HALT) - TO BE CHECKED!

            case 0x76: //HALT
                IsHalted = true;
                //Refer to the section HALT and Special reset in:
                //http://www.primrosebank.net/computers/z80/z80_special_reset.htm
                // "When HALT is low PC has already been incremented and the opcode fetched is for the instruction after HALT.
                // The halt state stops this instruction from being executed and PC from incrementing so this opcode is read
                // again and again until an exit condition occurs. When an interrupt occurs during the halt state PC is pushed
                // unchanged onto the stack as it is already the correct return address."
                //regs.PC--;
                break;

            #endregion

            #region Interrupts

            case 0xF3: //DI
                Iff1 = false;
                Iff2 = false;
                break;

            case 0xFB: //EI
                Iff1 = true;
                Iff2 = true;
                InterruptCount = 1;

                break;

            #endregion

            #region Opcodes with CB prefix

            case 0xCB:
                switch (FetchInstruction())
                {

                    #region Rotate instructions

                    case 0x00: //RLC B
                        Regs.B = Rlc_R(Regs.B);
                        break;

                    case 0x01: //RLC C
                        Regs.C = Rlc_R(Regs.C);
                        break;

                    case 0x02: //RLC D
                        Regs.D = Rlc_R(Regs.D);
                        break;

                    case 0x03: //RLC E
                        Regs.E = Rlc_R(Regs.E);
                        break;

                    case 0x04: //RLC H
                        Regs.H = Rlc_R(Regs.H);
                        break;

                    case 0x05: //RLC L
                        Regs.L = Rlc_R(Regs.L);
                        break;

                    case 0x06: //RLC (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Rlc_R(b));
                        break;
                    }

                    case 0x07: //RLC A
                        Regs.A = Rlc_R(Regs.A);
                        break;

                    case 0x08: //RRC B
                        Regs.B = Rrc_R(Regs.B);
                        break;

                    case 0x09: //RRC C
                        Regs.C = Rrc_R(Regs.C);
                        break;

                    case 0x0A: //RRC D
                        Regs.D = Rrc_R(Regs.D);
                        break;

                    case 0x0B: //RRC E
                        Regs.E = Rrc_R(Regs.E);
                        break;

                    case 0x0C: //RRC H
                        Regs.H = Rrc_R(Regs.H);
                        break;

                    case 0x0D: //RRC L
                        Regs.L = Rrc_R(Regs.L);
                        break;

                    case 0x0E: //RRC (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Rrc_R(b));
                        break;
                    }

                    case 0x0F: //RRC A
                        Regs.A = Rrc_R(Regs.A);
                        break;

                    case 0x10: //RL B
                        Regs.B = Rl_R(Regs.B);
                        break;

                    case 0x11: //RL C
                        Regs.C = Rl_R(Regs.C);
                        break;

                    case 0x12: //RL D
                        Regs.D = Rl_R(Regs.D);
                        break;

                    case 0x13: //RL E
                        Regs.E = Rl_R(Regs.E);
                        break;

                    case 0x14: //RL H
                        Regs.H = Rl_R(Regs.H);
                        break;

                    case 0x15: //RL L
                        Regs.L = Rl_R(Regs.L);
                        break;

                    case 0x16: //RL (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Rl_R(b));
                        break;
                    }

                    case 0x17: //RL A
                        Regs.A = Rl_R(Regs.A);
                        break;

                    case 0x18: //RR B
                        Regs.B = Rr_R(Regs.B);
                        break;

                    case 0x19: //RR C
                        Regs.C = Rr_R(Regs.C);
                        break;

                    case 0x1A: //RR D
                        Regs.D = Rr_R(Regs.D);
                        break;

                    case 0x1B: //RR E
                        Regs.E = Rr_R(Regs.E);
                        break;

                    case 0x1C: //RR H
                        Regs.H = Rr_R(Regs.H);
                        break;

                    case 0x1D: //RR L
                        Regs.L = Rr_R(Regs.L);
                        break;

                    case 0x1E: //RR (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Rr_R(b));
                        break;
                    }

                    case 0x1F: //RR A
                        Regs.A = Rr_R(Regs.A);
                        break;

                    #endregion

                    #region Register shifts

                    case 0x20: //SLA B
                        Regs.B = Sla_R(Regs.B);
                        break;

                    case 0x21: //SLA C
                        Regs.C = Sla_R(Regs.C);
                        break;

                    case 0x22: //SLA D
                        Regs.D = Sla_R(Regs.D);
                        break;

                    case 0x23: //SLA E
                        Regs.E = Sla_R(Regs.E);
                        break;

                    case 0x24: //SLA H
                        Regs.H = Sla_R(Regs.H);
                        break;

                    case 0x25: //SLA L
                        Regs.L = Sla_R(Regs.L);
                        break;

                    case 0x26: //SLA (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Sla_R(b));
                        break;
                    }

                    case 0x27: //SLA A
                        Regs.A = Sla_R(Regs.A);
                        break;

                    case 0x28: //SRA B
                        Regs.B = Sra_R(Regs.B);
                        break;

                    case 0x29: //SRA C
                        Regs.C = Sra_R(Regs.C);
                        break;

                    case 0x2A: //SRA D
                        Regs.D = Sra_R(Regs.D);
                        break;

                    case 0x2B: //SRA E
                        Regs.E = Sra_R(Regs.E);
                        break;

                    case 0x2C: //SRA H
                        Regs.H = Sra_R(Regs.H);
                        break;

                    case 0x2D: //SRA L
                        Regs.L = Sra_R(Regs.L);
                        break;

                    case 0x2E: //SRA (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Sra_R(b));
                        break;
                    }

                    case 0x2F: //SRA A
                        Regs.A = Sra_R(Regs.A);
                        break;

                    case 0x30: //SLL B
                        Regs.B = Sll_R(Regs.B);
                        break;

                    case 0x31: //SLL C
                        Regs.C = Sll_R(Regs.C);
                        break;

                    case 0x32: //SLL D
                        Regs.D = Sll_R(Regs.D);
                        break;

                    case 0x33: //SLL E
                        Regs.E = Sll_R(Regs.E);
                        break;

                    case 0x34: //SLL H
                        Regs.H = Sll_R(Regs.H);
                        break;

                    case 0x35: //SLL L
                        Regs.L = Sll_R(Regs.L);
                        break;

                    case 0x36: //SLL (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Sll_R(b));
                        break;
                    }
                    case 0x37: //SLL A
                        //tstates += 8;
                        Regs.A = Sll_R(Regs.A);
                        break;

                    case 0x38: //SRL B
                        //tstates += 8;
                        Regs.B = Srl_R(Regs.B);
                        break;

                    case 0x39: //SRL C
                        //tstates += 8;
                        Regs.C = Srl_R(Regs.C);
                        break;

                    case 0x3A: //SRL D
                        //tstates += 8;
                        Regs.D = Srl_R(Regs.D);
                        break;

                    case 0x3B: //SRL E
                        //tstates += 8;
                        Regs.E = Srl_R(Regs.E);
                        break;

                    case 0x3C: //SRL H
                        //tstates += 8;
                        Regs.H = Srl_R(Regs.H);
                        break;

                    case 0x3D: //SRL L
                        //tstates += 8;
                        Regs.L = Srl_R(Regs.L);
                        break;

                    case 0x3E: //SRL (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Srl_R(b));
                        break;
                    }

                    case 0x3F: //SRL A
                        Regs.A = Srl_R(Regs.A);
                        break;

                    #endregion

                    #region Bit test operation (BIT b, r)

                    case 0x40: //BIT 0, B
                        Bit_R(0, Regs.B);
                        break;

                    case 0x41: //BIT 0, C
                        Bit_R(0, Regs.C);
                        break;

                    case 0x42: //BIT 0, D
                        Bit_R(0, Regs.D);
                        break;

                    case 0x43: //BIT 0, E
                        Bit_R(0, Regs.E);
                        break;

                    case 0x44: //BIT 0, H
                        Bit_R(0, Regs.H);
                        break;

                    case 0x45: //BIT 0, L
                        Bit_R(0, Regs.L);
                        break;

                    case 0x46: //BIT 0, (regs.HL)
                        Bit_MemPtr(0, PeekByte(Regs.Hl));
                        Contend(Regs.Hl, 1, 1);
                        break;

                    case 0x47: //BIT 0, A
                        Bit_R(0, Regs.A);
                        break;

                    case 0x48: //BIT 1, B
                        Bit_R(1, Regs.B);
                        break;

                    case 0x49: //BIT 1, C
                        Bit_R(1, Regs.C);
                        break;

                    case 0x4A: //BIT 1, D
                        Bit_R(1, Regs.D);
                        break;

                    case 0x4B: //BIT 1, E
                        Bit_R(1, Regs.E);
                        break;

                    case 0x4C: //BIT 1, H
                        Bit_R(1, Regs.H);
                        break;

                    case 0x4D: //BIT 1, L
                        Bit_R(1, Regs.L);
                        break;

                    case 0x4E: //BIT 1, (regs.HL)
                        Bit_MemPtr(1, PeekByte(Regs.Hl));
                        Contend(Regs.Hl, 1, 1);
                        break;

                    case 0x4F: //BIT 1, A
                        Bit_R(1, Regs.A);
                        break;

                    case 0x50: //BIT 2, B
                        Bit_R(2, Regs.B);
                        break;

                    case 0x51: //BIT 2, C
                        Bit_R(2, Regs.C);
                        break;

                    case 0x52: //BIT 2, D
                        Bit_R(2, Regs.D);
                        break;

                    case 0x53: //BIT 2, E
                        Bit_R(2, Regs.E);
                        break;

                    case 0x54: //BIT 2, H
                        Bit_R(2, Regs.H);
                        break;

                    case 0x55: //BIT 2, L
                        Bit_R(2, Regs.L);
                        break;

                    case 0x56: //BIT 2, (regs.HL)
                        Bit_MemPtr(2, PeekByte(Regs.Hl));
                        Contend(Regs.Hl, 1, 1);

                        break;

                    case 0x57: //BIT 2, A
                        Bit_R(2, Regs.A);
                        break;

                    case 0x58: //BIT 3, B
                        Bit_R(3, Regs.B);
                        break;

                    case 0x59: //BIT 3, C
                        Bit_R(3, Regs.C);
                        break;

                    case 0x5A: //BIT 3, D
                        Bit_R(3, Regs.D);
                        break;

                    case 0x5B: //BIT 3, E
                        Bit_R(3, Regs.E);
                        break;

                    case 0x5C: //BIT 3, H
                        Bit_R(3, Regs.H);
                        break;

                    case 0x5D: //BIT 3, L
                        Bit_R(3, Regs.L);
                        break;

                    case 0x5E: //BIT 3, (regs.HL)
                        Bit_MemPtr(3, PeekByte(Regs.Hl));
                        Contend(Regs.Hl, 1, 1);

                        break;

                    case 0x5F: //BIT 3, A
                        Bit_R(3, Regs.A);
                        break;

                    case 0x60: //BIT 4, B
                        Bit_R(4, Regs.B);
                        break;

                    case 0x61: //BIT 4, C
                        Bit_R(4, Regs.C);
                        break;

                    case 0x62: //BIT 4, D
                        Bit_R(4, Regs.D);
                        break;

                    case 0x63: //BIT 4, E
                        Bit_R(4, Regs.E);
                        break;

                    case 0x64: //BIT 4, H
                        Bit_R(4, Regs.H);
                        break;

                    case 0x65: //BIT 4, L
                        Bit_R(4, Regs.L);
                        break;

                    case 0x66: //BIT 4, (regs.HL)
                        Bit_MemPtr(4, PeekByte(Regs.Hl));
                        Contend(Regs.Hl, 1, 1);

                        break;

                    case 0x67: //BIT 4, A
                        Bit_R(4, Regs.A);
                        break;

                    case 0x68: //BIT 5, B
                        Bit_R(5, Regs.B);
                        break;

                    case 0x69: //BIT 5, C
                        Bit_R(5, Regs.C);
                        break;

                    case 0x6A: //BIT 5, D
                        Bit_R(5, Regs.D);
                        break;

                    case 0x6B: //BIT 5, E
                        Bit_R(5, Regs.E);
                        break;

                    case 0x6C: //BIT 5, H
                        Bit_R(5, Regs.H);
                        break;

                    case 0x6D: //BIT 5, L
                        Bit_R(5, Regs.L);
                        break;

                    case 0x6E: //BIT 5, (regs.HL)
                        Bit_MemPtr(5, PeekByte(Regs.Hl));
                        Contend(Regs.Hl, 1, 1);

                        break;

                    case 0x6F: //BIT 5, A
                        Bit_R(5, Regs.A);
                        break;

                    case 0x70: //BIT 6, B
                        Bit_R(6, Regs.B);
                        break;

                    case 0x71: //BIT 6, C
                        Bit_R(6, Regs.C);
                        break;

                    case 0x72: //BIT 6, D
                        Bit_R(6, Regs.D);
                        break;

                    case 0x73: //BIT 6, E
                        Bit_R(6, Regs.E);
                        break;

                    case 0x74: //BIT 6, H
                        Bit_R(6, Regs.H);
                        break;

                    case 0x75: //BIT 6, L
                        Bit_R(6, Regs.L);
                        break;

                    case 0x76: //BIT 6, (regs.HL)
                        Bit_MemPtr(6, PeekByte(Regs.Hl));
                        Contend(Regs.Hl, 1, 1);

                        break;

                    case 0x77: //BIT 6, A
                        Bit_R(6, Regs.A);
                        break;

                    case 0x78: //BIT 7, B
                        Bit_R(7, Regs.B);
                        break;

                    case 0x79: //BIT 7, C
                        Bit_R(7, Regs.C);
                        break;

                    case 0x7A: //BIT 7, D
                        Bit_R(7, Regs.D);
                        break;

                    case 0x7B: //BIT 7, E
                        Bit_R(7, Regs.E);
                        break;

                    case 0x7C: //BIT 7, H
                        Bit_R(7, Regs.H);
                        break;

                    case 0x7D: //BIT 7, L
                        Bit_R(7, Regs.L);
                        break;

                    case 0x7E: //BIT 7, (regs.HL)
                        Bit_MemPtr(7, PeekByte(Regs.Hl));
                        Contend(Regs.Hl, 1, 1);

                        break;

                    case 0x7F: //BIT 7, A
                        Bit_R(7, Regs.A);
                        break;

                    #endregion

                    #region Reset bit operation (RES b, r)

                    case 0x80: //RES 0, B
                        Regs.B = Res_R(0, Regs.B);
                        break;

                    case 0x81: //RES 0, C
                        Regs.C = Res_R(0, Regs.C);
                        break;

                    case 0x82: //RES 0, D
                        Regs.D = Res_R(0, Regs.D);
                        break;

                    case 0x83: //RES 0, E
                        Regs.E = Res_R(0, Regs.E);
                        break;

                    case 0x84: //RES 0, H
                        Regs.H = Res_R(0, Regs.H);
                        break;

                    case 0x85: //RES 0, L
                        Regs.L = Res_R(0, Regs.L);
                        break;

                    case 0x86: //RES 0, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Res_R(0, b));
                        break;
                    }

                    case 0x87: //RES 0, A
                        Regs.A = Res_R(0, Regs.A);
                        break;

                    case 0x88: //RES 1, B
                        Regs.B = Res_R(1, Regs.B);
                        break;

                    case 0x89: //RES 1, C
                        Regs.C = Res_R(1, Regs.C);
                        break;

                    case 0x8A: //RES 1, D
                        Regs.D = Res_R(1, Regs.D);
                        break;

                    case 0x8B: //RES 1, E
                        Regs.E = Res_R(1, Regs.E);
                        break;

                    case 0x8C: //RES 1, H
                        //tstates += 8;
                        Regs.H = Res_R(1, Regs.H);
                        break;

                    case 0x8D: //RES 1, L
                        Regs.L = Res_R(1, Regs.L);
                        break;

                    case 0x8E: //RES 1, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Res_R(1, b));
                        break;
                    }

                    case 0x8F: //RES 1, A
                        Regs.A = Res_R(1, Regs.A);
                        break;

                    case 0x90: //RES 2, B
                        Regs.B = Res_R(2, Regs.B);
                        break;

                    case 0x91: //RES 2, C
                        Regs.C = Res_R(2, Regs.C);
                        break;

                    case 0x92: //RES 2, D
                        Regs.D = Res_R(2, Regs.D);
                        break;

                    case 0x93: //RES 2, E
                        Regs.E = Res_R(2, Regs.E);
                        break;

                    case 0x94: //RES 2, H
                        Regs.H = Res_R(2, Regs.H);
                        break;

                    case 0x95: //RES 2, L
                        Regs.L = Res_R(2, Regs.L);
                        break;

                    case 0x96: //RES 2, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Res_R(2, b));
                        break;
                    }

                    case 0x97: //RES 2, A
                        Regs.A = Res_R(2, Regs.A);
                        break;

                    case 0x98: //RES 3, B
                        Regs.B = Res_R(3, Regs.B);
                        break;

                    case 0x99: //RES 3, C
                        Regs.C = Res_R(3, Regs.C);
                        break;

                    case 0x9A: //RES 3, D
                        Regs.D = Res_R(3, Regs.D);
                        break;

                    case 0x9B: //RES 3, E
                        Regs.E = Res_R(3, Regs.E);
                        break;

                    case 0x9C: //RES 3, H
                        Regs.H = Res_R(3, Regs.H);
                        break;

                    case 0x9D: //RES 3, L
                        Regs.L = Res_R(3, Regs.L);
                        break;

                    case 0x9E: //RES 3, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Res_R(3, b));
                        break;
                    }

                    case 0x9F: //RES 3, A
                        Regs.A = Res_R(3, Regs.A);
                        break;

                    case 0xA0: //RES 4, B
                        Regs.B = Res_R(4, Regs.B);
                        break;

                    case 0xA1: //RES 4, C
                        Regs.C = Res_R(4, Regs.C);
                        break;

                    case 0xA2: //RES 4, D
                        Regs.D = Res_R(4, Regs.D);
                        break;

                    case 0xA3: //RES 4, E
                        Regs.E = Res_R(4, Regs.E);
                        break;

                    case 0xA4: //RES 4, H
                        Regs.H = Res_R(4, Regs.H);
                        break;

                    case 0xA5: //RES 4, L
                        Regs.L = Res_R(4, Regs.L);
                        break;

                    case 0xA6: //RES 4, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Res_R(4, b));
                        break;
                    }

                    case 0xA7: //RES 4, A
                        Regs.A = Res_R(4, Regs.A);
                        break;

                    case 0xA8: //RES 5, B
                        Regs.B = Res_R(5, Regs.B);
                        break;

                    case 0xA9: //RES 5, C
                        Regs.C = Res_R(5, Regs.C);
                        break;

                    case 0xAA: //RES 5, D
                        Regs.D = Res_R(5, Regs.D);
                        break;

                    case 0xAB: //RES 5, E
                        Regs.E = Res_R(5, Regs.E);
                        break;

                    case 0xAC: //RES 5, H
                        Regs.H = Res_R(5, Regs.H);
                        break;

                    case 0xAD: //RES 5, L
                        Regs.L = Res_R(5, Regs.L);
                        break;

                    case 0xAE: //RES 5, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Res_R(5, b));
                        break;
                    }

                    case 0xAF: //RES 5, A
                        Regs.A = Res_R(5, Regs.A);
                        break;

                    case 0xB0: //RES 6, B
                        Regs.B = Res_R(6, Regs.B);
                        break;

                    case 0xB1: //RES 6, C
                        Regs.C = Res_R(6, Regs.C);
                        break;

                    case 0xB2: //RES 6, D
                        Regs.D = Res_R(6, Regs.D);
                        break;

                    case 0xB3: //RES 6, E
                        Regs.E = Res_R(6, Regs.E);
                        break;

                    case 0xB4: //RES 6, H
                        Regs.H = Res_R(6, Regs.H);
                        break;

                    case 0xB5: //RES 6, L
                        Regs.L = Res_R(6, Regs.L);
                        break;

                    case 0xB6: //RES 6, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Res_R(6, b));
                        break;
                    }

                    case 0xB7: //RES 6, A
                        Regs.A = Res_R(6, Regs.A);
                        break;

                    case 0xB8: //RES 7, B
                        Regs.B = Res_R(7, Regs.B);
                        break;

                    case 0xB9: //RES 7, C
                        Regs.C = Res_R(7, Regs.C);
                        break;

                    case 0xBA: //RES 7, D
                        Regs.D = Res_R(7, Regs.D);
                        break;

                    case 0xBB: //RES 7, E
                        Regs.E = Res_R(7, Regs.E);
                        break;

                    case 0xBC: //RES 7, H
                        Regs.H = Res_R(7, Regs.H);
                        break;

                    case 0xBD: //RES 7, L
                        Regs.L = Res_R(7, Regs.L);
                        break;

                    case 0xBE: //RES 7, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Res_R(7, b));
                        break;
                    }
                    case 0xBF: //RES 7, A
                        Regs.A = Res_R(7, Regs.A);
                        break;

                    #endregion

                    #region Set bit operation (SET b, r)

                    case 0xC0: //SET 0, B
                        Regs.B = Set_R(0, Regs.B);
                        break;

                    case 0xC1: //SET 0, C
                        Regs.C = Set_R(0, Regs.C);
                        break;

                    case 0xC2: //SET 0, D
                        Regs.D = Set_R(0, Regs.D);
                        break;

                    case 0xC3: //SET 0, E
                        Regs.E = Set_R(0, Regs.E);
                        break;

                    case 0xC4: //SET 0, H
                        Regs.H = Set_R(0, Regs.H);
                        break;

                    case 0xC5: //SET 0, L
                        Regs.L = Set_R(0, Regs.L);
                        break;

                    case 0xC6: //SET 0, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Set_R(0, b));
                        break;
                    }

                    case 0xC7: //SET 0, A
                        Regs.A = Set_R(0, Regs.A);
                        break;

                    case 0xC8: //SET 1, B
                        Regs.B = Set_R(1, Regs.B);
                        break;

                    case 0xC9: //SET 1, C
                        Regs.C = Set_R(1, Regs.C);
                        break;

                    case 0xCA: //SET 1, D
                        Regs.D = Set_R(1, Regs.D);
                        break;

                    case 0xCB: //SET 1, E
                        Regs.E = Set_R(1, Regs.E);
                        break;

                    case 0xCC: //SET 1, H
                        Regs.H = Set_R(1, Regs.H);
                        break;

                    case 0xCD: //SET 1, L
                        Regs.L = Set_R(1, Regs.L);
                        break;

                    case 0xCE: //SET 1, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Set_R(1, b));
                        break;
                    }
                    case 0xCF: //SET 1, A
                        Regs.A = Set_R(1, Regs.A);
                        break;

                    case 0xD0: //SET 2, B
                        Regs.B = Set_R(2, Regs.B);
                        break;

                    case 0xD1: //SET 2, C
                        Regs.C = Set_R(2, Regs.C);
                        break;

                    case 0xD2: //SET 2, D
                        Regs.D = Set_R(2, Regs.D);
                        break;

                    case 0xD3: //SET 2, E
                        Regs.E = Set_R(2, Regs.E);
                        break;

                    case 0xD4: //SET 2, H
                        Regs.H = Set_R(2, Regs.H);
                        break;

                    case 0xD5: //SET 2, L
                        Regs.L = Set_R(2, Regs.L);
                        break;

                    case 0xD6: //SET 2, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Set_R(2, b));
                        break;
                    }

                    case 0xD7: //SET 2, A
                        Regs.A = Set_R(2, Regs.A);
                        break;

                    case 0xD8: //SET 3, B
                        Regs.B = Set_R(3, Regs.B);
                        break;

                    case 0xD9: //SET 3, C
                        Regs.C = Set_R(3, Regs.C);
                        break;

                    case 0xDA: //SET 3, D
                        Regs.D = Set_R(3, Regs.D);
                        break;

                    case 0xDB: //SET 3, E
                        Regs.E = Set_R(3, Regs.E);
                        break;

                    case 0xDC: //SET 3, H
                        Regs.H = Set_R(3, Regs.H);
                        break;

                    case 0xDD: //SET 3, L
                        Regs.L = Set_R(3, Regs.L);
                        break;

                    case 0xDE: //SET 3, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Set_R(3, b));
                        break;
                    }

                    case 0xDF: //SET 3, A
                        Regs.A = Set_R(3, Regs.A);
                        break;

                    case 0xE0: //SET 4, B
                        Regs.B = Set_R(4, Regs.B);
                        break;

                    case 0xE1: //SET 4, C
                        Regs.C = Set_R(4, Regs.C);
                        break;

                    case 0xE2: //SET 4, D
                        Regs.D = Set_R(4, Regs.D);
                        break;

                    case 0xE3: //SET 4, E
                        Regs.E = Set_R(4, Regs.E);
                        break;

                    case 0xE4: //SET 4, H
                        Regs.H = Set_R(4, Regs.H);
                        break;

                    case 0xE5: //SET 4, L
                        Regs.L = Set_R(4, Regs.L);
                        break;

                    case 0xE6: //SET 4, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Set_R(4, b));
                        break;
                    }

                    case 0xE7: //SET 4, A
                        Regs.A = Set_R(4, Regs.A);
                        break;

                    case 0xE8: //SET 5, B
                        Regs.B = Set_R(5, Regs.B);
                        break;

                    case 0xE9: //SET 5, C
                        Regs.C = Set_R(5, Regs.C);
                        break;

                    case 0xEA: //SET 5, D
                        Regs.D = Set_R(5, Regs.D);
                        break;

                    case 0xEB: //SET 5, E
                        Regs.E = Set_R(5, Regs.E);
                        break;

                    case 0xEC: //SET 5, H
                        Regs.H = Set_R(5, Regs.H);
                        break;

                    case 0xED: //SET 5, L
                        Regs.L = Set_R(5, Regs.L);
                        break;

                    case 0xEE: //SET 5, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Set_R(5, b));
                        break;
                    }
                    case 0xEF: //SET 5, A
                        Regs.A = Set_R(5, Regs.A);
                        break;

                    case 0xF0: //SET 6, B
                        Regs.B = Set_R(6, Regs.B);
                        break;

                    case 0xF1: //SET 6, C
                        Regs.C = Set_R(6, Regs.C);
                        break;

                    case 0xF2: //SET 6, D
                        Regs.D = Set_R(6, Regs.D);
                        break;

                    case 0xF3: //SET 6, E
                        Regs.E = Set_R(6, Regs.E);
                        break;

                    case 0xF4: //SET 6, H
                        Regs.H = Set_R(6, Regs.H);
                        break;

                    case 0xF5: //SET 6, L
                        Regs.L = Set_R(6, Regs.L);
                        break;

                    case 0xF6: //SET 6, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Set_R(6, b));
                        break;
                    }

                    case 0xF7: //SET 6, A
                        Regs.A = Set_R(6, Regs.A);
                        break;

                    case 0xF8: //SET 7, B
                        Regs.B = Set_R(7, Regs.B);
                        break;

                    case 0xF9: //SET 7, C
                        Regs.C = Set_R(7, Regs.C);
                        break;

                    case 0xFA: //SET 7, D
                        Regs.D = Set_R(7, Regs.D);
                        break;

                    case 0xFB: //SET 7, E
                        Regs.E = Set_R(7, Regs.E);
                        break;

                    case 0xFC: //SET 7, H
                        Regs.H = Set_R(7, Regs.H);
                        break;

                    case 0xFD: //SET 7, L
                        Regs.L = Set_R(7, Regs.L);
                        break;

                    case 0xFE: //SET 7, (regs.HL)
                    {
                        var b = PeekByte(Regs.Hl);
                        Contend(Regs.Hl, 1, 1);
                        PokeByte(Regs.Hl, Set_R(7, b));
                        break;
                    }

                    case 0xFF: //SET 7, A
                        Regs.A = Set_R(7, Regs.A);
                        break;

                    #endregion

                    //  default:
                    //      String msg = "ERROR: Could not handle DD " + opcode.ToString();
                    //      MessageBox.Show(msg, "Opcode handler",
                    //                  MessageBoxButtons.OKCancel, MessageBoxIcon.Error);
                    //      break;
                }
                break;

            #endregion

            #region Opcodes with DD prefix (includes DDCB)

            case 0xDD:
                switch (opcode = FetchInstruction())
                {

                    #region Addition instructions

                    case 0x09: //ADD regs.IX, regs.BC
                        Contend(Regs.Ir, 1, 7);
                        Regs.MemPtr = (ushort)(Regs.Ix + 1);
                        Regs.Ix = Add_RR(Regs.Ix, Regs.Bc);
                        break;

                    case 0x19: //ADD regs.IX, regs.DE
                        Contend(Regs.Ir, 1, 7);
                        Regs.MemPtr = (ushort)(Regs.Ix + 1);
                        Regs.Ix = Add_RR(Regs.Ix, Regs.De);
                        break;

                    case 0x29: //ADD regs.IX, regs.IX
                        Contend(Regs.Ir, 1, 7);
                        Regs.MemPtr = (ushort)(Regs.Ix + 1);
                        Regs.Ix = Add_RR(Regs.Ix, Regs.Ix);
                        break;

                    case 0x39: //ADD regs.IX, regs.SP
                        Contend(Regs.Ir, 1, 7);
                        Regs.MemPtr = (ushort)(Regs.Ix + 1);
                        Regs.Ix = Add_RR(Regs.Ix, Regs.Sp);
                        break;

                    case 0x84: //ADD A, IXH
                        Add_R(Regs.Ixh);
                        break;

                    case 0x85: //ADD A, IXL
                        Add_R(Regs.Ixl);
                        break;

                    case 0x86: //Add A, (regs.IX+d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Add_R(PeekByte(offset));
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    case 0x8C: //ADC A, IXH
                        Adc_R(Regs.Ixh);
                        break;

                    case 0x8D: //ADC A, IXL
                        Adc_R(Regs.Ixl);
                        break;

                    case 0x8E: //ADC A, (regs.IX+d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required
                        Contend(Regs.Pc, 1, 5);
                        Adc_R(PeekByte(offset));
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    #endregion

                    #region Subtraction instructions

                    case 0x94: //SUB A, IXH
                        Sub_R(Regs.Ixh);
                        break;

                    case 0x95: //SUB A, IXL
                        Sub_R(Regs.Ixl);
                        break;

                    case 0x96: //SUB (regs.IX + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required
                        Contend(Regs.Pc, 1, 5);
                        Sub_R(PeekByte(offset));
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    case 0x9C: //SBC A, IXH
                        Sbc_R(Regs.Ixh);
                        break;

                    case 0x9D: //SBC A, IXL
                        Sbc_R(Regs.Ixl);
                        break;

                    case 0x9E: //SBC A, (regs.IX + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required
                        Contend(Regs.Pc, 1, 5);
                        Regs.MemPtr = offset;
                        Sbc_R(PeekByte(offset));
                        Regs.Pc++;
                        break;
                    }

                    #endregion

                    #region Increment/Decrements

                    case 0x23: //INC regs.IX
                        Contend(Regs.Ir, 1, 2);
                        Regs.Ix++;
                        break;

                    case 0x24: //INC IXH
                        Regs.Ixh = Inc(Regs.Ixh);
                        break;

                    case 0x25: //DEC IXH
                        Regs.Ixh = Dec(Regs.Ixh);
                        break;

                    case 0x2B: //DEC regs.IX
                        Contend(Regs.Ir, 1, 2);
                        Regs.Ix--;
                        break;

                    case 0x2C: //INC IXL
                        Regs.Ixl = Inc(Regs.Ixl);
                        break;

                    case 0x2D: //DEC IXL
                        Regs.Ixl = Dec(Regs.Ixl);
                        break;

                    case 0x34: //INC (regs.IX + d)
                    {
                        var d = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + d); //The displacement required
                        Contend(Regs.Pc, 1, 5);
                        var b = Inc(PeekByte(offset));
                        Contend(offset, 1, 1);
                        PokeByte(offset, b);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    case 0x35: //DEC (regs.IX + d)
                    {
                        var d = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + d); //The displacement required
                        Contend(Regs.Pc, 1, 5);
                        var b = Dec(PeekByte(offset));
                        Contend(offset, 1, 1);
                        PokeByte(offset, b);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    #endregion

                    #region Bitwise operators

                    case 0xA4: //AND IXH
                        And_R(Regs.Ixh);
                        break;

                    case 0xA5: //AND IXL
                        And_R(Regs.Ixl);
                        break;

                    case 0xA6: //AND (regs.IX + d)
                    {
                        var d = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + d); //The displacement required
                        Contend(Regs.Pc, 1, 5);
                        And_R(PeekByte(offset));
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    case 0xAC: //XOR IXH
                        Xor_R(Regs.Ixh);
                        break;

                    case 0xAD: //XOR IXL
                        Xor_R(Regs.Ixl);
                        break;

                    case 0xAE: //XOR (regs.IX + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required
                        Contend(Regs.Pc, 1, 5);
                        Xor_R(PeekByte(offset));
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    case 0xB4: //OR IXH
                        Or_R(Regs.Ixh);
                        break;

                    case 0xB5: //OR IXL
                        Or_R(Regs.Ixl);
                        break;

                    case 0xB6: //OR (regs.IX + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required
                        Contend(Regs.Pc, 1, 5);
                        Or_R(PeekByte(offset));
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    #endregion

                    #region Compare operator

                    case 0xBC: //CP IXH
                        Cp_R(Regs.Ixh);
                        break;

                    case 0xBD: //CP IXL
                        Cp_R(Regs.Ixl);
                        break;

                    case 0xBE: //CP (regs.IX + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required
                        Contend(Regs.Pc, 1, 5);
                        Cp_R(PeekByte(offset));
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    #endregion

                    #region Load instructions

                    case 0x21: //LD regs.IX, nn
                        Regs.Ix = PeekWord(Regs.Pc);
                        Regs.Pc += 2;
                        break;

                    case 0x22: //LD (nn), regs.IX
                        _addr = PeekWord(Regs.Pc);
                        PokeWord(_addr, Regs.Ix);
                        Regs.Pc += 2;
                        Regs.MemPtr = (ushort)(_addr + 1);
                        break;

                    case 0x26: //LD IXH, n
                        Regs.Ixh = PeekByte(Regs.Pc);
                        Regs.Pc++;
                        break;

                    case 0x2A: //LD regs.IX, (nn)
                        _addr = PeekWord(Regs.Pc);
                        Regs.Ix = PeekWord(_addr);
                        Regs.MemPtr = (ushort)(_addr + 1);
                        Regs.Pc += 2;
                        break;

                    case 0x2E: //LD IXL, n
                        Regs.Ixl = PeekByte(Regs.Pc);
                        Regs.Pc++;
                        break;

                    case 0x36: //LD (regs.IX + d), n
                    {
                        var d = GetDisplacement(PeekByte(Regs.Pc));

                        var offset = (ushort)(Regs.Ix + d); //The displacement required
                        var b = PeekByte((ushort)(Regs.Pc + 1));
                        Contend(Regs.Pc + 1, 1, 2);

                        PokeByte(offset, b);
                        Regs.MemPtr = offset;
                        Regs.Pc += 2;
                        break;
                    }

                    case 0x44: //LD B, IXH
                        Regs.B = Regs.Ixh;
                        break;

                    case 0x45: //LD B, IXL
                        Regs.B = Regs.Ixl;
                        break;

                    case 0x46: //LD B, (regs.IX + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Regs.B = PeekByte(offset);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    case 0x4C: //LD C, IXH
                        Regs.C = Regs.Ixh;
                        break;

                    case 0x4D: //LD C, IXL
                        Regs.C = Regs.Ixl;
                        break;

                    case 0x4E: //LD C, (regs.IX + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Regs.C = PeekByte(offset);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                    }
                        break;

                    case 0x54: //LD D, IXH
                        //tstates += 4;
                        Regs.D = Regs.Ixh;
                        break;

                    case 0x55: //LD D, IXL
                        //tstates += 4;
                        Regs.D = Regs.Ixl;
                        break;

                    case 0x56: //LD D, (regs.IX + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Regs.D = PeekByte(offset);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                    }
                        break;

                    case 0x5C: //LD E, IXH
                        //tstates += 4;
                        Regs.E = Regs.Ixh;
                        break;

                    case 0x5D: //LD E, IXL
                        //tstates += 4;
                        Regs.E = Regs.Ixl;
                        break;

                    case 0x5E: //LD E, (regs.IX + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Regs.E = PeekByte(offset);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    case 0x60: //LD IXH, B
                        //tstates += 4;
                        Regs.Ixh = Regs.B;
                        break;

                    case 0x61: //LD IXH, C
                        //tstates += 4;
                        Regs.Ixh = Regs.C;
                        break;

                    case 0x62: //LD IXH, D
                        //tstates += 4;
                        Regs.Ixh = Regs.D;
                        break;

                    case 0x63: //LD IXH, E
                        //tstates += 4;
                        Regs.Ixh = Regs.E;
                        break;

                    case 0x64: //LD IXH, IXH
                        //tstates += 4;
                        Regs.Ixh = Regs.Ixh;
                        break;

                    case 0x65: //LD IXH, IXL
                        //tstates += 4;
                        Regs.Ixh = Regs.Ixl;
                        break;

                    case 0x66: //LD H, (regs.IX + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Regs.H = PeekByte(offset);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }
                    case 0x67: //LD IXH, A
                        //tstates += 4;
                        Regs.Ixh = Regs.A;
                        break;

                    case 0x68: //LD IXL, B
                        //tstates += 4;
                        Regs.Ixl = Regs.B;
                        break;

                    case 0x69: //LD IXL, C
                        //tstates += 4;
                        Regs.Ixl = Regs.C;
                        break;

                    case 0x6A: //LD IXL, D
                        //tstates += 4;
                        Regs.Ixl = Regs.D;
                        break;

                    case 0x6B: //LD IXL, E
                        //tstates += 4;
                        Regs.Ixl = Regs.E;
                        break;

                    case 0x6C: //LD IXL, IXH
                        //tstates += 4;
                        Regs.Ixl = Regs.Ixh;
                        break;

                    case 0x6D: //LD IXL, IXL
                        //tstates += 4;
                        Regs.Ixl = Regs.Ixl;
                        break;

                    case 0x6E: //LD L, (regs.IX + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Regs.L = PeekByte(offset);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    case 0x6F: //LD IXL, A
                        //tstates += 4;
                        Regs.Ixl = Regs.A;
                        break;

                    case 0x70: //LD (regs.IX + d), B
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        PokeByte(offset, Regs.B);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    case 0x71: //LD (regs.IX + d), C
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        PokeByte(offset, Regs.C);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    case 0x72: //LD (regs.IX + d), D
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        PokeByte(offset, Regs.D);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    case 0x73: //LD (regs.IX + d), E
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        PokeByte(offset, Regs.E);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    case 0x74: //LD (regs.IX + d), H
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        PokeByte(offset, Regs.H);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    case 0x75: //LD (regs.IX + d), L
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        PokeByte(offset, Regs.L);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    case 0x77: //LD (regs.IX + d), A
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        PokeByte(offset, Regs.A);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    case 0x7C: //LD A, IXH
                        Regs.A = Regs.Ixh;
                        break;

                    case 0x7D: //LD A, IXL
                        Regs.A = Regs.Ixl;
                        break;

                    case 0x7E: //LD A, (regs.IX + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Regs.A = PeekByte(offset);
                        Regs.MemPtr = offset;
                        Regs.Pc++;
                        break;
                    }

                    case 0xF9: //LD regs.SP, regs.IX
                        Contend(Regs.Ir, 1, 2);
                        Regs.Sp = Regs.Ix;
                        break;

                    #endregion

                    #region All DDCB instructions

                    case 0xCB:
                    {
                        _disp = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Ix + _disp); //The displacement required
                        Regs.Pc++;
                        //GetOpcode triggers memory execute event
                        //replacing with PeekByte for now
                        //opcode = GetOpcode(regs.PC);      //The opcode comes after the offset byte!
                        opcode = PeekByte(Regs.Pc);
                        Contend(Regs.Pc, 1, 2);
                        Regs.Pc++;
                        var b = PeekByte(offset);
                        Contend(offset, 1, 1);
                        // if ((opcode >= 0x40) && (opcode <= 0x7f))
                        Regs.MemPtr = offset;

                        switch (opcode)
                        {
                            case 0x00: //LD B, RLC (regs.IX+d)
                                Regs.B = Rlc_R(b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x01: //LD C, RLC (regs.IX+d)
                                Regs.C = Rlc_R(b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x02: //LD D, RLC (regs.IX+d)
                                Regs.D = Rlc_R(b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x03: //LD E, RLC (regs.IX+d)
                                Regs.E = Rlc_R(b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x04: //LD H, RLC (regs.IX+d)
                                Regs.H = Rlc_R(b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x05: //LD L, RLC (regs.IX+d)
                                Regs.L = Rlc_R(b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x06: //RLC (regs.IX + d)
                                PokeByte(offset, Rlc_R(b));
                                break;

                            case 0x07: //LD A, RLC (regs.IX+d)
                                Regs.A = Rlc_R(b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x08: //LD B, RRC (regs.IX+d)
                                Regs.B = Rrc_R(b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x09: //LD C, RRC (regs.IX+d)
                                Regs.C = Rrc_R(b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x0A: //LD D, RRC (regs.IX+d)
                                Regs.D = Rrc_R(b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x0B: //LD E, RRC (regs.IX+d)
                                Regs.E = Rrc_R(b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x0C: //LD H, RRC (regs.IX+d)
                                Regs.H = Rrc_R(b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x0D: //LD L, RRC (regs.IX+d)
                                Regs.L = Rrc_R(b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x0E: //RRC (regs.IX + d)
                                PokeByte(offset, Rrc_R(b));
                                break;

                            case 0x0F: //LD A, RRC (regs.IX+d)
                                Regs.A = Rrc_R(b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x10: //LD B, RL (regs.IX+d)
                                Regs.B = Rl_R(b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x11: //LD C, RL (regs.IX+d)
                                Regs.C = Rl_R(b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x12: //LD D, RL (regs.IX+d)
                                Regs.D = Rl_R(b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x13: //LD E, RL (regs.IX+d)
                                Regs.E = Rl_R(b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x14: //LD H, RL (regs.IX+d)
                                Regs.H = Rl_R(b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x15: //LD L, RL (regs.IX+d)
                                Regs.L = Rl_R(b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x16: //RL (regs.IX + d)
                                PokeByte(offset, Rl_R(b));

                                break;

                            case 0x17: //LD A, RL (regs.IX+d)
                                Regs.A = Rl_R(b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x18: //LD B, RR (regs.IX+d)
                                Regs.B = Rr_R(b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x19: //LD C, RR (regs.IX+d)
                                Regs.C = Rr_R(b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x1A: //LD D, RR (regs.IX+d)
                                Regs.D = Rr_R(b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x1B: //LD E, RR (regs.IX+d)
                                Regs.E = Rr_R(b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x1C: //LD H, RR (regs.IX+d)
                                Regs.H = Rr_R(b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x1D: //LD L, RR (regs.IX+d)
                                Regs.L = Rr_R(b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x1E: //RR (regs.IX + d)
                                PokeByte(offset, Rr_R(b));
                                break;

                            case 0x1F: //LD A, RR (regs.IX+d)
                                Regs.A = Rr_R(b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x20: //LD B, SLA (regs.IX+d)
                                Regs.B = Sla_R(b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x21: //LD C, SLA (regs.IX+d)
                                Regs.C = Sla_R(b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x22: //LD D, SLA (regs.IX+d)
                                Regs.D = Sla_R(b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x23: //LD E, SLA (regs.IX+d)
                                Regs.E = Sla_R(b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x24: //LD H, SLA (regs.IX+d)
                                Regs.H = Sla_R(b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x25: //LD L, SLA (regs.IX+d)
                                Regs.L = Sla_R(b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x26: //SLA (regs.IX + d)
                                PokeByte(offset, Sla_R(b));
                                break;

                            case 0x27: //LD A, SLA (regs.IX+d)
                                Regs.A = Sla_R(b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x28: //LD B, SRA (regs.IX+d)
                                Regs.B = Sra_R(b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x29: //LD C, SRA (regs.IX+d)
                                Regs.C = Sra_R(b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x2A: //LD D, SRA (regs.IX+d)
                                Regs.D = Sra_R(b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x2B: //LD E, SRA (regs.IX+d)
                                Regs.E = Sra_R(b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x2C: //LD H, SRA (regs.IX+d)
                                Regs.H = Sra_R(b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x2D: //LD L, SRA (regs.IX+d)
                                Regs.L = Sra_R(b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x2E: //SRA (regs.IX + d)
                                PokeByte(offset, Sra_R(b));
                                break;

                            case 0x2F: //LD A, SRA (regs.IX+d)
                                Regs.A = Sra_R(b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x30: //LD B, SLL (regs.IX+d)
                                Regs.B = Sll_R(b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x31: //LD C, SLL (regs.IX+d)
                                Regs.C = Sll_R(b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x32: //LD D, SLL (regs.IX+d)
                                Regs.D = Sll_R(b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x33: //LD E, SLL (regs.IX+d)
                                Regs.E = Sll_R(b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x34: //LD H, SLL (regs.IX+d)
                                Regs.H = Sll_R(b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x35: //LD L, SLL (regs.IX+d)
                                Regs.L = Sll_R(b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x36: //SLL (regs.IX + d)
                                PokeByte(offset, Sll_R(b));
                                break;

                            case 0x37: //LD A, SLL (regs.IX+d)
                                Regs.A = Sll_R(b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x38: //LD B, SRL (regs.IX+d)
                                Regs.B = Srl_R(b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x39: //LD C, SRL (regs.IX+d)
                                Regs.C = Srl_R(b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x3A: //LD D, SRL (regs.IX+d)
                                Regs.D = Srl_R(b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x3B: //LD E, SRL (regs.IX+d)
                                Regs.E = Srl_R(b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x3C: //LD H, SRL (regs.IX+d)
                                Regs.H = Srl_R(b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x3D: //LD L, SRL (regs.IX+d)
                                Regs.L = Srl_R(b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x3E: //SRL (regs.IX + d)
                                PokeByte(offset, Srl_R(b));
                                break;

                            case 0x3F: //LD A, SRL (regs.IX+d)
                                Regs.A = Srl_R(b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x40: //BIT 0, (regs.IX + d)
                            case 0x41: //BIT 0, (regs.IX + d)
                            case 0x42: //BIT 0, (regs.IX + d)
                            case 0x43: //BIT 0, (regs.IX + d)
                            case 0x44: //BIT 0, (regs.IX + d)
                            case 0x45: //BIT 0, (regs.IX + d)
                            case 0x46: //BIT 0, (regs.IX + d)
                            case 0x47: //BIT 0, (regs.IX + d)
                                Bit_MemPtr(0, b);

                                break;

                            case 0x48: //BIT 1, (regs.IX + d)
                            case 0x49: //BIT 1, (regs.IX + d)
                            case 0x4A: //BIT 1, (regs.IX + d)
                            case 0x4B: //BIT 1, (regs.IX + d)
                            case 0x4C: //BIT 1, (regs.IX + d)
                            case 0x4D: //BIT 1, (regs.IX + d)
                            case 0x4E: //BIT 1, (regs.IX + d)
                            case 0x4F: //BIT 1, (regs.IX + d)
                                Bit_MemPtr(1, b);

                                break;

                            case 0x50: //BIT 2, (regs.IX + d)
                            case 0x51: //BIT 2, (regs.IX + d)
                            case 0x52: //BIT 2, (regs.IX + d)
                            case 0x53: //BIT 2, (regs.IX + d)
                            case 0x54: //BIT 2, (regs.IX + d)
                            case 0x55: //BIT 2, (regs.IX + d)
                            case 0x56: //BIT 2, (regs.IX + d)
                            case 0x57: //BIT 2, (regs.IX + d)
                                Bit_MemPtr(2, b);

                                break;

                            case 0x58: //BIT 3, (regs.IX + d)
                            case 0x59: //BIT 3, (regs.IX + d)
                            case 0x5A: //BIT 3, (regs.IX + d)
                            case 0x5B: //BIT 3, (regs.IX + d)
                            case 0x5C: //BIT 3, (regs.IX + d)
                            case 0x5D: //BIT 3, (regs.IX + d)
                            case 0x5E: //BIT 3, (regs.IX + d)
                            case 0x5F: //BIT 3, (regs.IX + d)
                                Bit_MemPtr(3, b);

                                break;

                            case 0x60: //BIT 4, (regs.IX + d)
                            case 0x61: //BIT 4, (regs.IX + d)
                            case 0x62: //BIT 4, (regs.IX + d)
                            case 0x63: //BIT 4, (regs.IX + d)
                            case 0x64: //BIT 4, (regs.IX + d)
                            case 0x65: //BIT 4, (regs.IX + d)
                            case 0x66: //BIT 4, (regs.IX + d)
                            case 0x67: //BIT 4, (regs.IX + d)
                                Bit_MemPtr(4, b);

                                break;

                            case 0x68: //BIT 5, (regs.IX + d)
                            case 0x69: //BIT 5, (regs.IX + d)
                            case 0x6A: //BIT 5, (regs.IX + d)
                            case 0x6B: //BIT 5, (regs.IX + d)
                            case 0x6C: //BIT 5, (regs.IX + d)
                            case 0x6D: //BIT 5, (regs.IX + d)
                            case 0x6E: //BIT 5, (regs.IX + d)
                            case 0x6F: //BIT 5, (regs.IX + d)
                                Bit_MemPtr(5, b);

                                break;

                            case 0x70: //BIT 6, (regs.IX + d)
                            case 0x71: //BIT 6, (regs.IX + d)
                            case 0x72: //BIT 6, (regs.IX + d)
                            case 0x73: //BIT 6, (regs.IX + d)
                            case 0x74: //BIT 6, (regs.IX + d)
                            case 0x75: //BIT 6, (regs.IX + d)
                            case 0x76: //BIT 6, (regs.IX + d)
                            case 0x77: //BIT 6, (regs.IX + d)
                                Bit_MemPtr(6, b);

                                break;

                            case 0x78: //BIT 7, (regs.IX + d)
                            case 0x79: //BIT 7, (regs.IX + d)
                            case 0x7A: //BIT 7, (regs.IX + d)
                            case 0x7B: //BIT 7, (regs.IX + d)
                            case 0x7C: //BIT 7, (regs.IX + d)
                            case 0x7D: //BIT 7, (regs.IX + d)
                            case 0x7E: //BIT 7, (regs.IX + d)
                            case 0x7F: //BIT 7, (regs.IX + d)
                                Bit_MemPtr(7, b);

                                break;

                            case 0x80: //LD B, RES 0, (regs.IX+d)
                                Regs.B = Res_R(0, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x81: //LD C, RES 0, (regs.IX+d)
                                Regs.C = Res_R(0, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x82: //LD D, RES 0, (regs.IX+d)
                                Regs.D = Res_R(0, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x83: //LD E, RES 0, (regs.IX+d)
                                Regs.E = Res_R(0, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x84: //LD H, RES 0, (regs.IX+d)
                                Regs.H = Res_R(0, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x85: //LD L, RES 0, (regs.IX+d)
                                Regs.L = Res_R(0, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x86: //RES 0, (regs.IX + d)
                                PokeByte(offset, Res_R(0, b));
                                break;

                            case 0x87: //LD A, RES 0, (regs.IX+d)
                                Regs.A = Res_R(0, b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x88: //LD B, RES 1, (regs.IX+d)
                                Regs.B = Res_R(1, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x89: //LD C, RES 1, (regs.IX+d)
                                Regs.C = Res_R(1, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x8A: //LD D, RES 1, (regs.IX+d)
                                Regs.D = Res_R(1, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x8B: //LD E, RES 1, (regs.IX+d)
                                Regs.E = Res_R(1, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x8C: //LD H, RES 1, (regs.IX+d)
                                Regs.H = Res_R(1, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x8D: //LD L, RES 1, (regs.IX+d)
                                Regs.L = Res_R(1, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x8E: //RES 1, (regs.IX + d)
                                PokeByte(offset, Res_R(1, b));
                                break;

                            case 0x8F: //LD A, RES 1, (regs.IX+d)
                                Regs.A = Res_R(1, b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x90: //LD B, RES 2, (regs.IX+d)
                                Regs.B = Res_R(2, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x91: //LD C, RES 2, (regs.IX+d)
                                Regs.C = Res_R(2, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x92: //LD D, RES 2, (regs.IX+d)
                                Regs.D = Res_R(2, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x93: //LD E, RES 2, (regs.IX+d)
                                Regs.E = Res_R(2, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x94: //LD H, RES 2, (regs.IX+d)
                                Regs.H = Res_R(2, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x95: //LD L, RES 2, (regs.IX+d)
                                Regs.L = Res_R(2, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x96: //RES 2, (regs.IX + d)
                                PokeByte(offset, Res_R(2, b));
                                break;

                            case 0x97: //LD A, RES 2, (regs.IX+d)
                                Regs.A = Res_R(2, b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x98: //LD B, RES 3, (regs.IX+d)
                                Regs.B = Res_R(3, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x99: //LD C, RES 3, (regs.IX+d)
                                Regs.C = Res_R(3, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x9A: //LD D, RES 3, (regs.IX+d)
                                Regs.D = Res_R(3, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x9B: //LD E, RES 3, (regs.IX+d)
                                Regs.E = Res_R(3, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x9C: //LD H, RES 3, (regs.IX+d)
                                Regs.H = Res_R(3, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x9D: //LD L, RES 3, (regs.IX+d)
                                Regs.L = Res_R(3, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x9E: //RES 3, (regs.IX + d)
                                PokeByte(offset, Res_R(3, b));
                                break;

                            case 0x9F: //LD A, RES 3, (regs.IX+d)
                                Regs.A = Res_R(3, b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xA0: //LD B, RES 4, (regs.IX+d)
                                Regs.B = Res_R(4, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xA1: //LD C, RES 4, (regs.IX+d)
                                Regs.C = Res_R(4, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xA2: //LD D, RES 4, (regs.IX+d)
                                Regs.D = Res_R(4, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xA3: //LD E, RES 4, (regs.IX+d)
                                Regs.E = Res_R(4, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xA4: //LD H, RES 4, (regs.IX+d)
                                Regs.H = Res_R(4, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xA5: //LD L, RES 4, (regs.IX+d)
                                Regs.L = Res_R(4, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xA6: //RES 4, (regs.IX + d)
                                PokeByte(offset, Res_R(4, b));
                                break;

                            case 0xA7: //LD A, RES 4, (regs.IX+d)
                                Regs.A = Res_R(4, b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xA8: //LD B, RES 5, (regs.IX+d)
                                Regs.B = Res_R(5, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xA9: //LD C, RES 5, (regs.IX+d)
                                Regs.C = Res_R(5, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xAA: //LD D, RES 5, (regs.IX+d)
                                Regs.D = Res_R(5, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xAB: //LD E, RES 5, (regs.IX+d)
                                Regs.E = Res_R(5, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xAC: //LD H, RES 5, (regs.IX+d)
                                Regs.H = Res_R(5, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xAD: //LD L, RES 5, (regs.IX+d)
                                Regs.L = Res_R(5, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xAE: //RES 5, (regs.IX + d)
                                PokeByte(offset, Res_R(5, b));
                                break;

                            case 0xAF: //LD A, RES 5, (regs.IX+d)
                                Regs.A = Res_R(5, b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xB0: //LD B, RES 6, (regs.IX+d)
                                Regs.B = Res_R(6, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xB1: //LD C, RES 6, (regs.IX+d)
                                Regs.C = Res_R(6, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xB2: //LD D, RES 6, (regs.IX+d)
                                Regs.D = Res_R(6, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xB3: //LD E, RES 6, (regs.IX+d)
                                Regs.E = Res_R(6, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xB4: //LD H, RES 5, (regs.IX+d)
                                Regs.H = Res_R(6, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xB5: //LD L, RES 5, (regs.IX+d)
                                Regs.L = Res_R(6, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xB6: //RES 6, (regs.IX + d)
                                PokeByte(offset, Res_R(6, b));
                                break;

                            case 0xB7: //LD A, RES 5, (regs.IX+d)
                                Regs.A = Res_R(6, b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xB8: //LD B, RES 7, (regs.IX+d)
                                Regs.B = Res_R(7, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xB9: //LD C, RES 7, (regs.IX+d)
                                Regs.C = Res_R(7, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xBA: //LD D, RES 7, (regs.IX+d)
                                Regs.D = Res_R(7, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xBB: //LD E, RES 7, (regs.IX+d)
                                Regs.E = Res_R(7, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xBC: //LD H, RES 7, (regs.IX+d)
                                Regs.H = Res_R(7, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xBD: //LD L, RES 7, (regs.IX+d)
                                Regs.L = Res_R(7, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xBE: //RES 7, (regs.IX + d)
                                PokeByte(offset, Res_R(7, b));
                                break;

                            case 0xBF: //LD A, RES 7, (regs.IX+d)
                                Regs.A = Res_R(7, b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xC0: //LD B, SET 0, (regs.IX+d)
                                Regs.B = Set_R(0, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xC1: //LD C, SET 0, (regs.IX+d)
                                Regs.C = Set_R(0, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xC2: //LD D, SET 0, (regs.IX+d)
                                Regs.D = Set_R(0, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xC3: //LD E, SET 0, (regs.IX+d)
                                Regs.E = Set_R(0, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xC4: //LD H, SET 0, (regs.IX+d)
                                Regs.H = Set_R(0, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xC5: //LD L, SET 0, (regs.IX+d)
                                Regs.L = Set_R(0, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xC6: //SET 0, (regs.IX + d)
                                PokeByte(offset, Set_R(0, b));
                                break;

                            case 0xC7: //LD A, SET 0, (regs.IX+d)
                                Regs.A = Set_R(0, b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xC8: //LD B, SET 1, (regs.IX+d)
                                Regs.B = Set_R(1, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xC9: //LD C, SET 0, (regs.IX+d)
                                Regs.C = Set_R(1, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xCA: //LD D, SET 1, (regs.IX+d)
                                Regs.D = Set_R(1, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xCB: //LD E, SET 1, (regs.IX+d)
                                Regs.E = Set_R(1, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xCC: //LD H, SET 1, (regs.IX+d)
                                Regs.H = Set_R(1, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xCD: //LD L, SET 1, (regs.IX+d)
                                Regs.L = Set_R(1, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xCE: //SET 1, (regs.IX + d)
                                PokeByte(offset, Set_R(1, b));
                                break;

                            case 0xCF: //LD A, SET 1, (regs.IX+d)
                                Regs.A = Set_R(1, b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xD0: //LD B, SET 2, (regs.IX+d)
                                Regs.B = Set_R(2, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xD1: //LD C, SET 2, (regs.IX+d)
                                Regs.C = Set_R(2, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xD2: //LD D, SET 2, (regs.IX+d)
                                Regs.D = Set_R(2, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xD3: //LD E, SET 2, (regs.IX+d)
                                Regs.E = Set_R(2, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xD4: //LD H, SET 21, (regs.IX+d)
                                Regs.H = Set_R(2, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xD5: //LD L, SET 2, (regs.IX+d)
                                Regs.L = Set_R(2, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xD6: //SET 2, (regs.IX + d)
                                PokeByte(offset, Set_R(2, b));
                                break;

                            case 0xD7: //LD A, SET 2, (regs.IX+d)
                                Regs.A = Set_R(2, b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xD8: //LD B, SET 3, (regs.IX+d)
                                Regs.B = Set_R(3, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xD9: //LD C, SET 3, (regs.IX+d)
                                Regs.C = Set_R(3, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xDA: //LD D, SET 3, (regs.IX+d)
                                Regs.D = Set_R(3, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xDB: //LD E, SET 3, (regs.IX+d)
                                Regs.E = Set_R(3, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xDC: //LD H, SET 21, (regs.IX+d)
                                Regs.H = Set_R(3, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xDD: //LD L, SET 3, (regs.IX+d)
                                Regs.L = Set_R(3, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xDE: //SET 3, (regs.IX + d)
                                PokeByte(offset, Set_R(3, b));
                                break;

                            case 0xDF: //LD A, SET 3, (regs.IX+d)
                                Regs.A = Set_R(3, b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xE0: //LD B, SET 4, (regs.IX+d)
                                Regs.B = Set_R(4, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xE1: //LD C, SET 4, (regs.IX+d)
                                Regs.C = Set_R(4, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xE2: //LD D, SET 4, (regs.IX+d)
                                Regs.D = Set_R(4, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xE3: //LD E, SET 4, (regs.IX+d)
                                Regs.E = Set_R(4, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xE4: //LD H, SET 4, (regs.IX+d)
                                Regs.H = Set_R(4, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xE5: //LD L, SET 3, (regs.IX+d)
                                Regs.L = Set_R(4, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xE6: //SET 4, (regs.IX + d)
                                PokeByte(offset, Set_R(4, b));
                                break;

                            case 0xE7: //LD A, SET 4, (regs.IX+d)
                                Regs.A = Set_R(4, b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xE8: //LD B, SET 5, (regs.IX+d)
                                Regs.B = Set_R(5, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xE9: //LD C, SET 5, (regs.IX+d)
                                Regs.C = Set_R(5, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xEA: //LD D, SET 5, (regs.IX+d)
                                Regs.D = Set_R(5, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xEB: //LD E, SET 5, (regs.IX+d)
                                Regs.E = Set_R(5, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xEC: //LD H, SET 5, (regs.IX+d)
                                Regs.H = Set_R(5, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xED: //LD L, SET 5, (regs.IX+d)
                                Regs.L = Set_R(5, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xEE: //SET 5, (regs.IX + d)
                                PokeByte(offset, Set_R(5, b));
                                break;

                            case 0xEF: //LD A, SET 5, (regs.IX+d)
                                Regs.A = Set_R(5, b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xF0: //LD B, SET 6, (regs.IX+d)
                                Regs.B = Set_R(6, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xF1: //LD C, SET 6, (regs.IX+d)
                                Regs.C = Set_R(6, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xF2: //LD D, SET 6, (regs.IX+d)
                                Regs.D = Set_R(6, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xF3: //LD E, SET 6, (regs.IX+d)
                                Regs.E = Set_R(6, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xF4: //LD H, SET 6, (regs.IX+d)
                                Regs.H = Set_R(6, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xF5: //LD L, SET 6, (regs.IX+d)
                                Regs.L = Set_R(6, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xF6: //SET 6, (regs.IX + d)
                                PokeByte(offset, Set_R(6, b));
                                break;

                            case 0xF7: //LD A, SET 6, (regs.IX+d)
                                Regs.A = Set_R(6, b);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xF8: //LD B, SET 7, (regs.IX+d)
                                Regs.B = Set_R(7, b);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xF9: //LD C, SET 7, (regs.IX+d)
                                Regs.C = Set_R(7, b);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xFA: //LD D, SET 7, (regs.IX+d)
                                Regs.D = Set_R(7, b);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xFB: //LD E, SET 7, (regs.IX+d)
                                Regs.E = Set_R(7, b);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xFC: //LD H, SET 7, (regs.IX+d)
                                Regs.H = Set_R(7, b);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xFD: //LD L, SET 7, (regs.IX+d)
                                Regs.L = Set_R(7, b);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xFE: //SET 7, (regs.IX + d)
                                PokeByte(offset, Set_R(7, b));
                                break;

                            case 0xFF: //LD A, SET 7, (regs.IX + D)
                                Regs.A = Set_R(7, b);
                                PokeByte(offset, Regs.A);
                                break;

                            default:
                                var msg = "ERROR: Could not handle DDCB " + opcode;
                                Debug.WriteLine(msg);
                                break;
                        }
                        break;
                    }

                    #endregion

                    #region Pop/Push instructions

                    case 0xE1: //POP regs.IX
                        Regs.Ix = PopStack();
                        break;

                    case 0xE5: //PUSH regs.IX
                        Contend(Regs.Ir, 1, 1);
                        PushStack(Regs.Ix);
                        break;

                    #endregion

                    #region Exchange instruction

                    case 0xE3: //EX (regs.SP), regs.IX
                        //disp = regs.IX;
                        _addr = PeekWord(Regs.Sp);
                        Contend(Regs.Sp + 1, 1, 1);
                        PokeByte((ushort)(Regs.Sp + 1), (byte)(Regs.Ix >> 8));
                        PokeByte(Regs.Sp, (byte)(Regs.Ix & 0xff));
                        Contend(Regs.Sp, 1, 2);
                        Regs.Ix = _addr;
                        Regs.MemPtr = Regs.Ix;
                        break;

                    #endregion

                    #region Jump instruction

                    case 0xE9: //JP (regs.IX)
                        Regs.Pc = Regs.Ix;
                        break;

                    #endregion

                    //  case 0xED:
                    //     MessageBox.Show("DD ED encountered!", "Opcode handler",
                    //                 MessageBoxButtons.OKCancel, MessageBoxIcon.Error);
                    //      break;

                    default:
                        //According to Sean's doc: http://z80.info/z80sean.txt
                        //If a DDxx or FDxx instruction is not listed, it should operate as
                        //without the DD or FD prefix, and the DD or FD prefix itself should
                        //operate as a NOP.
                        Execute(opcode); //Try to excute it as a normal instruction then
                        break;
                }
                break;

            #endregion

            #region Opcodes with ED prefix

            case 0xED:
                opcode = FetchInstruction();
                if (opcode < 0x40)
                {
                }
                else
                    switch (opcode)
                    {
                        case 0x40: //IN B, (C)
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Regs.B = In_BC();
                            break;

                        case 0x41: //Out (C), B
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Out(Regs.Bc, Regs.B);
                            break;

                        case 0x42: //SBC regs.HL, regs.BC
                            Contend(Regs.Ir, 1, 7);
                            Regs.MemPtr = (ushort)(Regs.Hl + 1);
                            Sbc_RR(Regs.Bc);
                            break;

                        case 0x43: //LD (nn), regs.BC
                        {
                            var dsp = PeekWord(Regs.Pc);
                            PokeWord(dsp, Regs.Bc);
                            Regs.MemPtr = (ushort)(dsp + 1);
                            Regs.Pc += 2;
                            break;
                        }
                        case 0x44: //NEG
                        {
                            var b = Regs.A;
                            Regs.A = 0;
                            Sub_R(b); //Sets flags correctly for NEG as well!
                            break;
                        }

                        case 0x45: //RETN
                            Regs.Pc = PopStack();
                            Iff1 = Iff2;
                            Regs.MemPtr = Regs.Pc;
                            break;

                        case 0x46: //IM0
                            InterruptMode = 0;
                            break;

                        case 0x47: //LD I, A
                            Contend(Regs.Ir, 1, 1);
                            Regs.I = Regs.A;
                            break;

                        case 0x48: //IN C, (C)
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Regs.C = In_BC();
                            break;

                        case 0x49: //Out (C), C
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Out(Regs.Bc, Regs.C);
                            break;

                        case 0x4A: //ADC regs.HL, regs.BC
                            Contend(Regs.Ir, 1, 7);
                            Regs.MemPtr = (ushort)(Regs.Hl + 1);
                            Adc_RR(Regs.Bc);
                            break;

                        case 0x4B: //LD regs.BC, (nn)
                        {
                            var dsp = PeekWord(Regs.Pc);
                            Regs.Bc = PeekWord(dsp);
                            Regs.MemPtr = (ushort)(dsp + 1);
                            Regs.Pc += 2;
                            break;
                        }

                        case 0x4C: //NEG
                        {
                            var b = Regs.A;
                            Regs.A = 0;
                            Sub_R(b); //Sets flags correctly for NEG as well!
                            break;
                        }
                        case 0x4D: //RETI
                            Regs.Pc = PopStack();
                            Iff1 = Iff2;
                            Regs.MemPtr = Regs.Pc;
                            break;

                        case 0x4F: //LD R, A
                            Contend(Regs.Ir, 1, 1);
                            Regs.R = Regs.RBit7 = Regs.A;
                            break;

                        case 0x50: //IN D, (C)
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Regs.D = In_BC();
                            break;

                        case 0x51: //Out (C), D
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Out(Regs.Bc, Regs.D);
                            break;

                        case 0x52: //SBC regs.HL, regs.DE
                            Contend(Regs.Ir, 1, 7);
                            Regs.MemPtr = (ushort)(Regs.Hl + 1);
                            Sbc_RR(Regs.De);
                            break;

                        case 0x53: //LD (nn), regs.DE
                        {
                            var dsp = PeekWord(Regs.Pc);
                            PokeWord(dsp, Regs.De);
                            Regs.MemPtr = (ushort)(dsp + 1);
                            Regs.Pc += 2;
                            break;
                        }
                        case 0x54: //NEG
                        {
                            var b = Regs.A;
                            Regs.A = 0;
                            Sub_R(b); //Sets flags correctly for NEG as well!
                            break;
                        }
                        case 0x55: //RETN
                            Regs.Pc = PopStack();
                            Iff1 = Iff2;
                            Regs.MemPtr = Regs.Pc;
                            break;

                        case 0x56: //IM1
                            InterruptMode = 1;
                            break;

                        case 0x57: //LD A, I
                            Contend(Regs.Ir, 1, 1);
                            Regs.A = Regs.I;
                            Regs.F = (byte)(Regs.F & BitFCarry | _sz53[Regs.A]);
                            Regs.F |= (byte)(Iff2 ? BitFParity : 0);
                            ParityBitNeedsReset = true;
                            break;

                        case 0x58: //IN E, (C)
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Regs.E = In_BC();
                            break;

                        case 0x59: //Out (C), E
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Out(Regs.Bc, Regs.E);
                            //t_states = 0;
                            break;

                        case 0x5A: //ADC regs.HL, regs.DE
                            Contend(Regs.Ir, 1, 7);
                            Regs.MemPtr = (ushort)(Regs.Hl + 1);
                            Adc_RR(Regs.De);
                            break;

                        case 0x5B: //LD regs.DE, (nn)
                        {
                            var dsp = PeekWord(Regs.Pc);
                            Regs.De = PeekWord(dsp);
                            Regs.MemPtr = (ushort)(dsp + 1);
                            Regs.Pc += 2;
                            break;
                        }
                        case 0x5C: //NEG
                        {
                            var b = Regs.A;
                            Regs.A = 0;
                            Sub_R(b); //Sets flags correctly for NEG as well!
                            break;
                        }
                        case 0x5D: //RETN
                            Regs.Pc = PopStack();
                            Iff1 = Iff2;
                            Regs.MemPtr = Regs.Pc;
                            break;

                        case 0x5E: //IM2
                            InterruptMode = 2;
                            break;

                        case 0x5F: //LD A, R
                            Contend(Regs.Ir, 1, 1);
                            Regs.A = (byte)(Regs.R & 0x7f | Regs.RBit7 & 0x80);
                            Regs.F = (byte)(Regs.F & BitFCarry | _sz53[Regs.A] | (Iff2 ? BitFParity : 0));
                            ParityBitNeedsReset = true;
                            break;

                        case 0x60: //IN H, (C)
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Regs.H = In_BC();
                            break;

                        case 0x61: //Out (C), H
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Out(Regs.Bc, Regs.H);
                            break;

                        case 0x62: //SBC regs.HL, regs.HL
                            Contend(Regs.Ir, 1, 7);
                            Regs.MemPtr = (ushort)(Regs.Hl + 1);
                            Sbc_RR(Regs.Hl);
                            break;

                        case 0x63: //LD (nn), regs.HL
                        {
                            var dsp = PeekWord(Regs.Pc);
                            PokeWord(dsp, Regs.Hl);
                            Regs.MemPtr = (ushort)(dsp + 1);
                            Regs.Pc += 2;
                            break;
                        }
                        case 0x64: //NEG
                        {
                            var b = Regs.A;
                            Regs.A = 0;
                            Sub_R(b); //Sets flags correctly for NEG as well!
                            break;
                        }
                        case 0x65: //RETN
                            Regs.Pc = PopStack();
                            Iff1 = Iff2;
                            Regs.MemPtr = Regs.Pc;
                            break;

                        case 0x67: //RRD
                            temp = Regs.A;
                            var data = PeekByte(Regs.Hl);
                            Regs.A = (byte)(Regs.A & 0xf0 | data & 0x0f);
                            data = (byte)(data >> 4 | temp << 4);
                            Contend(Regs.Hl, 1, 4);
                            PokeByte(Regs.Hl, data);
                            Regs.MemPtr = (ushort)(Regs.Hl + 1);
                            SetSign((Regs.A & BitFSign) != 0);
                            SetF3((Regs.A & BitF3) != 0);
                            SetF5((Regs.A & BitF5) != 0);
                            SetZero(Regs.A == 0);
                            // SetParity(GetParity(A));
                            SetParity(_parity[Regs.A]);
                            SetHalf(false);
                            SetNeg(false);
                            break;

                        case 0x68: //IN L, (C)
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Regs.L = In_BC();
                            break;

                        case 0x69: //Out (C), L
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Out(Regs.Bc, Regs.L);
                            break;

                        case 0x6A: //ADC regs.HL, regs.HL
                            Contend(Regs.Ir, 1, 7);
                            Regs.MemPtr = (ushort)(Regs.Hl + 1);
                            Adc_RR(Regs.Hl);
                            break;

                        case 0x6B: //LD regs.HL, (nn)
                        {
                            var dsp = PeekWord(Regs.Pc);
                            Regs.Hl = PeekWord(dsp);
                            Regs.MemPtr = (ushort)(dsp + 1);
                            Regs.Pc += 2;
                            break;
                        }
                        case 0x6C: //NEG
                        {
                            var b = Regs.A;
                            Regs.A = 0;
                            Sub_R(b); //Sets flags correctly for NEG as well!
                            break;
                        }
                        case 0x6D: //RETN
                            Regs.Pc = PopStack();
                            Iff1 = Iff2;
                            Regs.MemPtr = Regs.Pc;
                            break;

                        case 0x6F: //RLD
                            temp = Regs.A;
                            data = PeekByte(Regs.Hl);
                            Regs.A = (byte)(Regs.A & 0xf0 | data >> 4);
                            data = (byte)(data << 4 | temp & 0x0f);
                            Contend(Regs.Hl, 1, 4);
                            PokeByte(Regs.Hl, data);
                            Regs.MemPtr = (ushort)(Regs.Hl + 1);
                            SetSign((Regs.A & BitFSign) != 0);
                            SetF3((Regs.A & BitF3) != 0);
                            SetF5((Regs.A & BitF5) != 0);
                            SetZero(Regs.A == 0);
                            // SetParity(GetParity(A)); // Not sure what to do here!
                            SetParity(_parity[Regs.A]);
                            SetHalf(false);
                            SetNeg(false);
                            break;

                        case 0x70: //IN (C)
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            In_BC();
                            break;

                        case 0x71:
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Out(Regs.Bc, 0);
                            break;

                        case 0x72: //SBC regs.HL, regs.SP
                            Contend(Regs.Ir, 1, 7);
                            Regs.MemPtr = (ushort)(Regs.Hl + 1);
                            Sbc_RR(Regs.Sp);
                            break;

                        case 0x73: //LD (nn), regs.SP
                        {
                            var dsp = PeekWord(Regs.Pc);
                            PokeWord(dsp, Regs.Sp);
                            Regs.MemPtr = (ushort)(dsp + 1);
                            Regs.Pc += 2;
                            break;
                        }
                        case 0x74: //NEG
                        {
                            var b = Regs.A;
                            Regs.A = 0;
                            Sub_R(b); //Sets flags correctly for NEG as well!
                            break;
                        }
                        case 0x75: //RETN
                            Regs.Pc = PopStack();
                            Iff1 = Iff2;
                            Regs.MemPtr = Regs.Pc;
                            break;

                        case 0x76: //IM 1
                            InterruptMode = 1;
                            break;

                        case 0x78: //IN A, (C)
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Regs.A = In_BC();
                            break;

                        case 0x79: //Out (C), A
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Out(Regs.Bc, Regs.A);
                            break;

                        case 0x7A: //ADC regs.HL, regs.SP
                            Contend(Regs.Ir, 1, 7);
                            Regs.MemPtr = (ushort)(Regs.Hl + 1);
                            Adc_RR(Regs.Sp);
                            break;

                        case 0x7B: //LD regs.SP, (nn)
                        {
                            var dsp = PeekWord(Regs.Pc);
                            Regs.Sp = PeekWord(dsp);
                            Regs.MemPtr = (ushort)(dsp + 1);
                            Regs.Pc += 2;
                            break;
                        }
                        case 0x7C: //NEG
                        {
                            var b = Regs.A;
                            Regs.A = 0;
                            Sub_R(b); //Sets flags correctly for NEG as well!
                            break;
                        }
                        case 0x7D: //RETN
                            Regs.Pc = PopStack();
                            Iff1 = Iff2;
                            Regs.MemPtr = Regs.Pc;
                            break;

                        case 0x7E: //IM 2
                            InterruptMode = 2;
                            break;

                        case 0xA0: //LDI
                        {
                            var b = PeekByte(Regs.Hl);
                            PokeByte(Regs.De, b);
                            Contend(Regs.De, 1, 2);
                            Regs.Hl++;
                            Regs.De++;
                            Regs.Bc--;
                            b += Regs.A;
                            Regs.F = (byte)(Regs.F & (BitFCarry | BitFZero | BitFSign)
                                            | (Regs.Bc != 0 ? BitFParity : 0)
                                            | b & BitF3 | ((b & 0x02) != 0 ? BitF5 : 0));
                            break;
                        }
                        case 0xA1: //CPI
                        {
                            var b = PeekByte(Regs.Hl);
                            var lastCarry = (Regs.F & BitFCarry) != 0;
                            Cp_R(b);
                            Contend(Regs.Hl, 1, 5);
                            Regs.Hl++;
                            Regs.Bc--;

                            Regs.MemPtr++;
                            SetCarry(lastCarry);
                            SetParity(Regs.Bc != 0);
                            SetF3((Regs.A - b - ((Regs.F & BitFHalf) >> 4) & 0xff & BitF3) != 0);
                            SetF5((Regs.A - b - ((Regs.F & BitFHalf) >> 4) & 0xff & BitFNeg) != 0);
                            break;
                        }
                        case 0xA2: //INI
                            Contend(Regs.Ir, 1, 1);
                            var result = In_BC();
                            PokeByte(Regs.Hl, result);
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Regs.B = Dec(Regs.B);
                            Regs.Hl++;
                            SetNeg((result & BitFSign) != 0);
                            _carry = (Regs.C + 1 & 0xff) + result;
                            SetCarry(_carry > 0xff);
                            SetHalf((Regs.F & BitFCarry) != 0);
                            SetParity(_parity[_carry & 0x7 ^ Regs.B]);
                            break;

                        case 0xA3: //OUTI
                        {
                            Contend(Regs.Ir, 1, 1);

                            Regs.B = Dec(Regs.B);
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            var b = PeekByte(Regs.Hl);
                            Out(Regs.Bc, b);

                            Regs.Hl++;
                            SetNeg((b & BitFSign) != 0);
                            SetCarry(b + Regs.L > 0xff);
                            SetHalf((Regs.F & BitFCarry) != 0);

                            SetParity(_parity[b + Regs.L & 0x7 ^ Regs.B]);
                            //SetZero(B == 0);
                            break;
                        }
                        case 0xA8: //LDD
                        {
                            var b = PeekByte(Regs.Hl);
                            PokeByte(Regs.De, b);
                            Contend(Regs.De, 1, 2);

                            Regs.Hl--;
                            Regs.De--;
                            Regs.Bc--;
                            b += Regs.A;
                            Regs.F = (byte)(Regs.F & (BitFCarry | BitFZero | BitFSign)
                                            | (Regs.Bc != 0 ? BitFParity : 0)
                                            | b & BitF3 | ((b & 0x02) != 0 ? BitF5 : 0));
                            break;
                        }
                        case 0xA9: //CPD
                        {
                            var lastCarry = (Regs.F & BitFCarry) != 0;
                            var b = PeekByte(Regs.Hl);
                            Cp_R(b);
                            Contend(Regs.Hl, 1, 5);
                            Regs.Hl--;
                            Regs.Bc--;
                            SetParity(Regs.Bc != 0);
                            SetF3((Regs.A - b - ((Regs.F & BitFHalf) >> 4) & 0xff & BitF3) != 0);
                            SetF5((Regs.A - b - ((Regs.F & BitFHalf) >> 4) & 0xff & BitFNeg) != 0);
                            SetCarry(lastCarry);
                            Regs.MemPtr--;
                            break;
                        }
                        case 0xAA: //IND
                            Contend(Regs.Ir, 1, 1);
                            result = In_BC();
                            PokeByte(Regs.Hl, result);
                            Regs.MemPtr = (ushort)(Regs.Bc - 1);
                            Regs.B = Dec(Regs.B);
                            Regs.Hl--;
                            SetNeg((result & BitFSign) != 0);
                            _carry = (Regs.C - 1 & 0xff) + result;
                            SetCarry(_carry > 0xff);
                            SetHalf((Regs.F & BitFCarry) != 0);
                            SetParity(_parity[_carry & 0x7 ^ Regs.B]);
                            break;

                        case 0xAB: //OUTD
                        {
                            Contend(Regs.Ir, 1, 1);

                            Regs.B = Dec(Regs.B);
                            Regs.MemPtr = (ushort)(Regs.Bc - 1);

                            var b = PeekByte(Regs.Hl);
                            Out(Regs.Bc, b);

                            Regs.Hl--;

                            SetNeg((b & BitFSign) != 0);
                            SetCarry(b + Regs.L > 0xff);
                            SetHalf((Regs.F & BitFCarry) != 0);

                            SetParity(_parity[b + Regs.L & 0x7 ^ Regs.B]);
                            break;
                        }
                        case 0xB0: //LDIR
                        {
                            var b = PeekByte(Regs.Hl);
                            PokeByte(Regs.De, b);
                            Contend(Regs.De, 1, 2);

                            if (Regs.Bc != 1)
                            {
                                Regs.MemPtr = (ushort)(Regs.Pc - 1); //points to B0 byte
                            }

                            Regs.Bc--;
                            if (Regs.Bc != 0)
                            {
                                Contend(Regs.De, 1, 5);
                                Regs.Pc -= 2;
                                SetF3((Regs.Pc & Bit11) != 0);
                                SetF5((Regs.Pc & Bit13) != 0);
                            }
                            else
                            {
                                SetF3((b + Regs.A & BitF3) != 0);
                                SetF5((b + Regs.A & BitFNeg) != 0);
                            }

                            SetNeg(false);
                            SetHalf(false);
                            SetParity(Regs.Bc != 0);
                            Regs.Hl++;
                            Regs.De++;

                            break;
                        }
                        case 0xB1: //CPIR
                        {
                            var lastCarry = (Regs.F & BitFCarry) != 0;
                            var b = PeekByte(Regs.Hl);
                            Cp_R(b);
                            Contend(Regs.Hl, 1, 5);

                            if (Regs.Bc == 1 || Regs.A == b)
                            {
                                Regs.MemPtr++;
                            }
                            else
                            {
                                Regs.MemPtr = (ushort)(Regs.Pc - 1);
                            }
                            Regs.Bc--;
                            SetCarry(lastCarry);
                            SetParity(Regs.Bc != 0);

                            if (Regs.Bc != 0 && (Regs.F & BitFZero) == 0)
                            {
                                Contend(Regs.Hl, 1, 5);
                                Regs.Pc -= 2;
                                SetF3((Regs.Pc & Bit11) != 0);
                                SetF5((Regs.Pc & Bit13) != 0);
                            }
                            else
                            {
                                SetF3((Regs.A - b - ((Regs.F & BitFHalf) >> 4) & 0xff & BitF3) != 0);
                                SetF5((Regs.A - b - ((Regs.F & BitFHalf) >> 4) & 0xff & BitFNeg) != 0);
                            }
                            Regs.Hl++;

                            break;
                        }

                        case 0xB2: //INIR
                            Contend(Regs.Ir, 1, 1);
                            result = In_BC();
                            PokeByte(Regs.Hl, result);
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);
                            Regs.B = Dec(Regs.B);
                            Regs.Hl++;

                            SetNeg((result & BitFSign) != 0);
                            _carry = (Regs.C + 1 & 0xff) + result;
                            SetCarry(_carry > 0xff);
                            SetHalf((Regs.F & BitFCarry) != 0);
                            SetParity(_parity[_carry & 0x7 ^ Regs.B]);

                            if (Regs.B != 0)
                            {
                                Contend(Regs.Hl, 1, 5);
                                Regs.MemPtr = (ushort)(Regs.Pc - 1);
                                Regs.Pc -= 2;
                                SetF3((Regs.Pc & Bit11) != 0);
                                SetF5((Regs.Pc & Bit13) != 0);
                                int b = Regs.B;

                                if ((Regs.F & BitFCarry) != 0)
                                {
                                    b += (Regs.F & BitFNeg) != 0 ? -1 : 1;
                                    _half = b ^ Regs.B;
                                    SetHalf((_half & BitFHalf) != 0);
                                }
                                SetParity((_parity[Regs.F & BitFParity] ^ _parity[b & 0x7]) != 0);
                            }
                            break;

                        case 0xB3: //OTIR       
                        {
                            Contend(Regs.Ir, 1, 1);
                            Regs.B = Dec(Regs.B);
                            Regs.MemPtr = (ushort)(Regs.Bc + 1);

                            var b = PeekByte(Regs.Hl);

                            Out(Regs.Bc, b);
                            Regs.Hl++;
                            var blockIoResult = b + Regs.L;

                            SetNeg((b & BitFSign) != 0);
                            SetCarry(blockIoResult > 0xff);
                            SetHalf((Regs.F & BitFCarry) != 0);
                            SetParity(_parity[blockIoResult & 0x7 ^ Regs.B]);

                            if (Regs.B != 0)
                            {
                                Contend(Regs.Bc, 1, 5);
                                Regs.MemPtr = (ushort)(Regs.Pc - 1);
                                Regs.Pc -= 2;
                                SetF3((Regs.Pc & Bit11) != 0);
                                SetF5((Regs.Pc & Bit13) != 0);
                                int bAdj = Regs.B;

                                if ((Regs.F & BitFCarry) != 0)
                                {
                                    bAdj += (Regs.F & BitFNeg) != 0 ? -1 : 1;
                                    _half = bAdj ^ Regs.B;
                                    SetHalf((_half & BitFHalf) != 0);
                                }
                                SetParity((_parity[Regs.F & BitFParity] ^ _parity[bAdj & 0x7]) != 0);
                            }

                            break;
                        }
                        case 0xB8: //LDDR
                        {
                            var b = PeekByte(Regs.Hl);
                            PokeByte(Regs.De, b);
                            Contend(Regs.De, 1, 2);

                            SetNeg(false);
                            SetHalf(false);

                            if (Regs.Bc != 1)
                            {
                                Regs.MemPtr = (ushort)(Regs.Pc - 1);
                            }

                            Regs.Bc--;

                            if (Regs.Bc != 0)
                            {
                                Contend(Regs.De, 1, 5);
                                Regs.Pc -= 2;
                                SetF3((Regs.Pc & Bit11) != 0);
                                SetF5((Regs.Pc & Bit13) != 0);
                            }
                            else
                            {
                                SetF3((b + Regs.A & BitF3) != 0);
                                SetF5((b + Regs.A & BitFNeg) != 0);
                            }
                            SetParity(Regs.Bc != 0);
                            Regs.Hl--;
                            Regs.De--;

                            break;
                        }
                        case 0xB9: //CPDR
                        {
                            var lastCarry = (Regs.F & BitFCarry) != 0;
                            var b = PeekByte(Regs.Hl);
                            Cp_R(b);
                            Contend(Regs.Hl, 1, 5);

                            if (Regs.Bc == 1 || Regs.A == b)
                            {
                                Regs.MemPtr--;
                            }
                            else
                            {
                                Regs.MemPtr = (ushort)(Regs.Pc - 1);
                            }

                            Regs.Bc--;
                            SetCarry(lastCarry);
                            SetParity(Regs.Bc != 0);

                            if (Regs.Bc != 0 && (Regs.F & BitFZero) == 0)
                            {
                                Contend(Regs.Hl, 1, 5);
                                Regs.Pc -= 2;
                                SetF3((Regs.Pc & Bit11) != 0);
                                SetF5((Regs.Pc & Bit13) != 0);
                            }
                            else
                            {
                                SetF3((Regs.A - b - ((Regs.F & BitFHalf) >> 4) & 0xff & BitF3) != 0);
                                SetF5((Regs.A - b - ((Regs.F & BitFHalf) >> 4) & 0xff & BitFNeg) != 0);
                            }
                            Regs.Hl--;
                            break;
                        }
                        case 0xBA: //INDR
                            Contend(Regs.Ir, 1, 1);
                            result = In_BC();
                            PokeByte(Regs.Hl, result);
                            Regs.MemPtr = (ushort)(Regs.Bc - 1);
                            Regs.B = Dec(Regs.B);

                            SetNeg((result & BitFSign) != 0);
                            _carry = (Regs.C - 1 & 0xff) + result;
                            SetCarry(_carry > 0xff);
                            SetHalf((Regs.F & BitFCarry) != 0);
                            SetParity(_parity[_carry & 0x7 ^ Regs.B]);

                            if (Regs.B != 0)
                            {
                                Contend(Regs.Hl, 1, 5);
                                Regs.MemPtr = (ushort)(Regs.Pc - 1);
                                Regs.Pc -= 2;
                                SetF3((Regs.Pc & Bit11) != 0);
                                SetF5((Regs.Pc & Bit13) != 0);
                                int b = Regs.B;
                                if ((Regs.F & BitFCarry) != 0)
                                {
                                    b += (result & BitFNeg) != 0 ? -1 : 1;
                                    _half = b ^ Regs.B;
                                    SetHalf((_half & BitFHalf) != 0);
                                }
                                SetParity((_parity[Regs.F & BitFParity] ^ _parity[b & 0x7]) != 0);
                            }
                            Regs.Hl--;
                            break;

                        case 0xBB: //OTDR
                        {
                            Contend(Regs.Ir, 1, 1);
                            Regs.B = Dec(Regs.B);
                            Regs.MemPtr = (ushort)(Regs.Bc - 1);

                            var b = PeekByte(Regs.Hl);
                            Out(Regs.Bc, b);
                            Regs.Hl--;

                            var blockIoResult = b + Regs.L;
                            SetCarry(blockIoResult > 0xff);
                            SetParity(_parity[blockIoResult & 0x7 ^ Regs.B]);
                            SetHalf((Regs.F & BitFCarry) != 0);
                            SetNeg((b & BitFSign) != 0);

                            if (Regs.B != 0)
                            {
                                Contend(Regs.Bc, 1, 5);
                                Regs.MemPtr = (ushort)(Regs.Pc - 1);
                                Regs.Pc -= 2;
                                SetF3((Regs.Pc & Bit11) != 0);
                                SetF5((Regs.Pc & Bit13) != 0);
                                int bAdj = Regs.B;

                                if ((Regs.F & BitFCarry) != 0)
                                {
                                    bAdj += (Regs.F & BitFNeg) != 0 ? -1 : 1;
                                    _half = bAdj ^ Regs.B;
                                    SetHalf((_half & BitFHalf) != 0);
                                }
                                SetParity((_parity[Regs.F & BitFParity] ^ _parity[bAdj & 0x7]) != 0);
                            }

                            break;
                        }
                    }
                break;

            #endregion

            #region Opcodes with FD prefix (includes FDCB)

            case 0xFD:
                switch (opcode = FetchInstruction())
                {

                    #region Addition instructions

                    case 0x09: //ADD regs.IY, regs.BC
                        Contend(Regs.Ir, 1, 7);
                        Regs.MemPtr = (ushort)(Regs.Iy + 1);
                        Regs.Iy = Add_RR(Regs.Iy, Regs.Bc);
                        break;

                    case 0x19: //ADD regs.IY, regs.DE
                        Contend(Regs.Ir, 1, 7);
                        Regs.MemPtr = (ushort)(Regs.Iy + 1);
                        Regs.Iy = Add_RR(Regs.Iy, Regs.De);
                        break;

                    case 0x29: //ADD regs.IY, regs.IY
                        Contend(Regs.Ir, 1, 7);
                        Regs.MemPtr = (ushort)(Regs.Iy + 1);
                        Regs.Iy = Add_RR(Regs.Iy, Regs.Iy);
                        break;

                    case 0x39: //ADD regs.IY, regs.SP
                        Contend(Regs.Ir, 1, 7);
                        Regs.MemPtr = (ushort)(Regs.Iy + 1);
                        Regs.Iy = Add_RR(Regs.Iy, Regs.Sp);
                        break;

                    case 0x84: //ADD A, IYH
                        Add_R(Regs.Iyh);
                        break;

                    case 0x85: //ADD A, IYL
                        Add_R(Regs.Iyl);
                        break;

                    case 0x86: //Add A, (regs.IY+d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Add_R(PeekByte(offset));
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }
                    case 0x8C: //ADC A, IYH
                        Adc_R(Regs.Iyh);
                        break;

                    case 0x8D: //ADC A, IYL
                        Adc_R(Regs.Iyl);
                        break;

                    case 0x8E: //ADC A, (regs.IY+d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Adc_R(PeekByte(offset));
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    #endregion

                    #region Subtraction instructions

                    case 0x94: //SUB A, IYH
                        Sub_R(Regs.Iyh);
                        break;

                    case 0x95: //SUB A, IYL
                        Sub_R(Regs.Iyl);
                        break;

                    case 0x96: //SUB (regs.IY + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Sub_R(PeekByte(offset));
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    case 0x9C: //SBC A, IYH
                        Sbc_R(Regs.Iyh);
                        break;

                    case 0x9D: //SBC A, IYL
                        Sbc_R(Regs.Iyl);
                        break;

                    case 0x9E: //SBC A, (regs.IY + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Sbc_R(PeekByte(offset));
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    #endregion

                    #region Increment/Decrements

                    case 0x23: //INC regs.IY
                        Contend(Regs.Ir, 1, 2);
                        Regs.Iy++;
                        break;

                    case 0x24: //INC IYH
                        Regs.Iyh = Inc(Regs.Iyh);
                        break;

                    case 0x25: //DEC IYH
                        Regs.Iyh = Dec(Regs.Iyh);
                        break;

                    case 0x2B: //DEC regs.IY
                        Contend(Regs.Ir, 1, 2);
                        Regs.Iy--;
                        break;

                    case 0x2C: //INC IYL
                        Regs.Iyl = Inc(Regs.Iyl);
                        break;

                    case 0x2D: //DEC IYL
                        Regs.Iyl = Dec(Regs.Iyl);
                        break;

                    case 0x34: //INC (regs.IY + d)
                    {
                        var d = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + d); //The displacement required
                        Contend(Regs.Pc, 1, 5);
                        var b = Inc(PeekByte(offset));
                        Contend(offset, 1, 1);
                        PokeByte(offset, b);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }
                    case 0x35: //DEC (regs.IY + d)
                    {
                        var d = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + d); //The displacement required
                        Contend(Regs.Pc, 1, 5);
                        var b = Dec(PeekByte(offset));
                        Contend(offset, 1, 1);
                        PokeByte(offset, b);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    #endregion

                    #region Bitwise operators

                    case 0xA4: //AND IYH
                        And_R(Regs.Iyh);
                        break;

                    case 0xA5: //AND IYL
                        And_R(Regs.Iyl);
                        break;

                    case 0xA6: //AND (regs.IY + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        And_R(PeekByte(offset));
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }
                    case 0xAC: //XOR IYH
                        Xor_R(Regs.Iyh);
                        break;

                    case 0xAD: //XOR IYL
                        Xor_R(Regs.Iyl);
                        break;

                    case 0xAE: //XOR (regs.IY + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Xor_R(PeekByte(offset));
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    case 0xB4: //OR IYH
                        Or_R(Regs.Iyh);
                        break;

                    case 0xB5: //OR IYL
                        Or_R(Regs.Iyl);
                        break;

                    case 0xB6: //OR (regs.IY + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Or_R(PeekByte(offset));
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    #endregion

                    #region Compare operator

                    case 0xBC: //CP IYH
                        Cp_R(Regs.Iyh);
                        break;

                    case 0xBD: //CP IYL
                        Cp_R(Regs.Iyl);
                        break;

                    case 0xBE: //CP (regs.IY + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Cp_R(PeekByte(offset));
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    #endregion

                    #region Load instructions

                    case 0x21: //LD regs.IY, nn
                        Regs.Iy = PeekWord(Regs.Pc);
                        Regs.Pc += 2;
                        break;

                    case 0x22: //LD (nn), regs.IY
                        _addr = PeekWord(Regs.Pc);
                        PokeWord(_addr, Regs.Iy);
                        Regs.Pc += 2;
                        Regs.MemPtr = (ushort)(_addr + 1);
                        break;

                    case 0x26: //LD IYH, n
                        Regs.Iyh = PeekByte(Regs.Pc);
                        Regs.Pc++;
                        break;

                    case 0x2A: //LD regs.IY, (nn)
                        _addr = PeekWord(Regs.Pc);
                        Regs.Iy = PeekWord(_addr);
                        Regs.Pc += 2;
                        Regs.MemPtr = (ushort)(_addr + 1);
                        break;

                    case 0x2E: //LD IYL, n
                        Regs.Iyl = PeekByte(Regs.Pc);
                        Regs.Pc++;
                        break;

                    case 0x36: //LD (regs.IY + d), n
                    {
                        var d = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + d); //The displacement required

                        var b = PeekByte((ushort)(Regs.Pc + 1));
                        Contend(Regs.Pc + 1, 1, 2);
                        PokeByte(offset, b);
                        Regs.Pc += 2;
                        Regs.MemPtr = offset;
                        break;
                    }
                    case 0x44: //LD B, IYH
                        Regs.B = Regs.Iyh;
                        break;

                    case 0x45: //LD B, IYL
                        Regs.B = Regs.Iyl;
                        break;

                    case 0x46: //LD B, (regs.IY + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required
                        Contend(Regs.Pc, 1, 5);

                        Regs.B = PeekByte(offset);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }
                    case 0x4C: //LD C, IYH
                        Regs.C = Regs.Iyh;
                        break;

                    case 0x4D: //LD C, IYL
                        Regs.C = Regs.Iyl;
                        break;

                    case 0x4E: //LD C, (regs.IY + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required
                        Contend(Regs.Pc, 1, 5);

                        Regs.C = PeekByte(offset);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    case 0x54: //LD D, IYH
                        //tstates += 4;
                        Regs.D = Regs.Iyh;
                        break;

                    case 0x55: //LD D, IYL
                        //tstates += 4;
                        Regs.D = Regs.Iyl;
                        break;

                    case 0x56: //LD D, (regs.IY + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required
                        Contend(Regs.Pc, 1, 5);

                        Regs.D = PeekByte(offset);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    case 0x5C: //LD E, IYH
                        //tstates += 4;
                        Regs.E = Regs.Iyh;
                        break;

                    case 0x5D: //LD E, IYL
                        //tstates += 4;
                        Regs.E = Regs.Iyl;
                        break;

                    case 0x5E: //LD E, (regs.IY + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required
                        Contend(Regs.Pc, 1, 5);

                        Regs.E = PeekByte(offset);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    case 0x60: //LD IYH, B
                        //tstates += 4;
                        Regs.Iyh = Regs.B;
                        break;

                    case 0x61: //LD IYH, C
                        //tstates += 4;
                        Regs.Iyh = Regs.C;
                        break;

                    case 0x62: //LD IYH, D
                        //tstates += 4;
                        Regs.Iyh = Regs.D;
                        break;

                    case 0x63: //LD IYH, E
                        //tstates += 4;
                        Regs.Iyh = Regs.E;
                        break;

                    case 0x64: //LD IYH, IYH
                        //tstates += 4;
                        Regs.Iyh = Regs.Iyh;
                        break;

                    case 0x65: //LD IYH, IYL
                        //tstates += 4;
                        Regs.Iyh = Regs.Iyl;
                        break;

                    case 0x66: //LD H, (regs.IY + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required
                        Contend(Regs.Pc, 1, 5);

                        Regs.H = PeekByte(offset);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    case 0x67: //LD IYH, A
                        //tstates += 4;
                        Regs.Iyh = Regs.A;
                        break;

                    case 0x68: //LD IYL, B
                        //tstates += 4;
                        Regs.Iyl = Regs.B;
                        break;

                    case 0x69: //LD IYL, C
                        //tstates += 4;
                        Regs.Iyl = Regs.C;
                        break;

                    case 0x6A: //LD IYL, D
                        //tstates += 4;
                        Regs.Iyl = Regs.D;
                        break;

                    case 0x6B: //LD IYL, E
                        //tstates += 4;
                        Regs.Iyl = Regs.E;
                        break;

                    case 0x6C: //LD IYL, IYH
                        //tstates += 4;
                        Regs.Iyl = Regs.Iyh;
                        break;

                    case 0x6D: //LD IYL, IYL
                        //tstates += 4;
                        Regs.Iyl = Regs.Iyl;
                        break;

                    case 0x6E: //LD L, (regs.IY + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required
                        Contend(Regs.Pc, 1, 5);

                        Regs.L = PeekByte(offset);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    case 0x6F: //LD IYL, A
                        //tstates += 4;
                        Regs.Iyl = Regs.A;
                        break;

                    case 0x70: //LD (regs.IY + d), B
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        PokeByte(offset, Regs.B);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    case 0x71: //LD (regs.IY + d), C
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        PokeByte(offset, Regs.C);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    case 0x72: //LD (regs.IY + d), D
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        PokeByte(offset, Regs.D);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    case 0x73: //LD (regs.IY + d), E
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        PokeByte(offset, Regs.E);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    case 0x74: //LD (regs.IY + d), H
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        PokeByte(offset, Regs.H);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    case 0x75: //LD (regs.IY + d), L
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        PokeByte(offset, Regs.L);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    case 0x77: //LD (regs.IY + d), A
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        PokeByte(offset, Regs.A);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }

                    case 0x7C: //LD A, IYH
                        Regs.A = Regs.Iyh;
                        break;

                    case 0x7D: //LD A, IYL
                        Regs.A = Regs.Iyl;
                        break;

                    case 0x7E: //LD A, (regs.IY + d)
                    {
                        var b = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + b); //The displacement required

                        Contend(Regs.Pc, 1, 5);
                        Regs.A = PeekByte(offset);
                        Regs.Pc++;
                        Regs.MemPtr = offset;
                        break;
                    }
                    case 0xF9: //LD regs.SP, regs.IY
                        Contend(Regs.Ir, 1, 2);
                        Regs.Sp = Regs.Iy;
                        break;

                    #endregion

                    #region All FDCB instructions

                    case 0xCB:
                    {
                        var d = GetDisplacement(PeekByte(Regs.Pc));
                        var offset = (ushort)(Regs.Iy + d); //The displacement required
                        Regs.Pc++;

                        //TEMP
                        //opcode = GetOpcode(regs.PC);      //The opcode comes after the offset byte!
                        opcode = PeekByte(Regs.Pc);

                        Contend(Regs.Pc, 1, 2);
                        Regs.Pc++;
                        var dsp = PeekByte(offset);
                        Contend(offset, 1, 1);
                        // if ((opcode >= 0x40) && (opcode <= 0x7f))
                        Regs.MemPtr = offset;

                        switch (opcode)
                        {
                            case 0x00: //LD B, RLC (regs.IY+d)
                                Regs.B = Rlc_R(dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x01: //LD C, RLC (regs.IY+d)
                                Regs.C = Rlc_R(dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x02: //LD D, RLC (regs.IY+d)
                                Regs.D = Rlc_R(dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x03: //LD E, RLC (regs.IY+d)
                                Regs.E = Rlc_R(dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x04: //LD H, RLC (regs.IY+d)
                                Regs.H = Rlc_R(dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x05: //LD L, RLC (regs.IY+d)
                                Regs.L = Rlc_R(dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x06: //RLC (regs.IY + d)
                                PokeByte(offset, Rlc_R(dsp));
                                break;

                            case 0x07: //LD A, RLC (regs.IY+d)
                                Regs.A = Rlc_R(dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x08: //LD B, RRC (regs.IY+d)
                                Regs.B = Rrc_R(dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x09: //LD C, RRC (regs.IY+d)
                                Regs.C = Rrc_R(dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x0A: //LD D, RRC (regs.IY+d)
                                Regs.D = Rrc_R(dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x0B: //LD E, RRC (regs.IY+d)
                                Regs.E = Rrc_R(dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x0C: //LD H, RRC (regs.IY+d)
                                Regs.H = Rrc_R(dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x0D: //LD L, RRC (regs.IY+d)
                                Regs.L = Rrc_R(dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x0E: //RRC (regs.IY + d)
                                PokeByte(offset, Rrc_R(dsp));
                                break;

                            case 0x0F: //LD A, RRC (regs.IY+d)
                                Regs.A = Rrc_R(dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x10: //LD B, RL (regs.IY+d)
                                Regs.B = Rl_R(dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x11: //LD C, RL (regs.IY+d)
                                Regs.C = Rl_R(dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x12: //LD D, RL (regs.IY+d)
                                Regs.D = Rl_R(dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x13: //LD E, RL (regs.IY+d)
                                Regs.E = Rl_R(dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x14: //LD H, RL (regs.IY+d)
                                Regs.H = Rl_R(dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x15: //LD L, RL (regs.IY+d)
                                Regs.L = Rl_R(dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x16: //RL (regs.IY + d)
                                PokeByte(offset, Rl_R(dsp));

                                break;

                            case 0x17: //LD A, RL (regs.IY+d)
                                Regs.A = Rl_R(dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x18: //LD B, RR (regs.IY+d)
                                Regs.B = Rr_R(dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x19: //LD C, RR (regs.IY+d)
                                Regs.C = Rr_R(dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x1A: //LD D, RR (regs.IY+d)
                                Regs.D = Rr_R(dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x1B: //LD E, RR (regs.IY+d)
                                Regs.E = Rr_R(dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x1C: //LD H, RR (regs.IY+d)
                                Regs.H = Rr_R(dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x1D: //LD L, RRC (regs.IY+d)
                                Regs.L = Rr_R(dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x1E: //RR (regs.IY + d)
                                PokeByte(offset, Rr_R(dsp));
                                break;

                            case 0x1F: //LD A, RRC (regs.IY+d)
                                Regs.A = Rr_R(dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x20: //LD B, SLA (regs.IY+d)
                                Regs.B = Sla_R(dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x21: //LD C, SLA (regs.IY+d)
                                Regs.C = Sla_R(dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x22: //LD D, SLA (regs.IY+d)
                                Regs.D = Sla_R(dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x23: //LD E, SLA (regs.IY+d)
                                Regs.E = Sla_R(dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x24: //LD H, SLA (regs.IY+d)
                                Regs.H = Sla_R(dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x25: //LD L, SLA (regs.IY+d)
                                Regs.L = Sla_R(dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x26: //SLA (regs.IY + d)
                                PokeByte(offset, Sla_R(dsp));
                                break;

                            case 0x27: //LD A, SLA (regs.IY+d)
                                Regs.A = Sla_R(dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x28: //LD B, SRA (regs.IY+d)
                                Regs.B = Sra_R(dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x29: //LD C, SRA (regs.IY+d)
                                Regs.C = Sra_R(dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x2A: //LD D, SRA (regs.IY+d)
                                Regs.D = Sra_R(dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x2B: //LD E, SRA (regs.IY+d)
                                Regs.E = Sra_R(dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x2C: //LD H, SRA (regs.IY+d)
                                Regs.H = Sra_R(dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x2D: //LD L, SRA (regs.IY+d)
                                Regs.L = Sra_R(dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x2E: //SRA (regs.IY + d)
                                PokeByte(offset, Sra_R(dsp));
                                break;

                            case 0x2F: //LD A, SRA (regs.IY+d)
                                Regs.A = Sra_R(dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x30: //LD B, SLL (regs.IY+d)
                                Regs.B = Sll_R(dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x31: //LD C, SLL (regs.IY+d)
                                Regs.C = Sll_R(dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x32: //LD D, SLL (regs.IY+d)
                                Regs.D = Sll_R(dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x33: //LD E, SLL (regs.IY+d)
                                Regs.E = Sll_R(dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x34: //LD H, SLL (regs.IY+d)
                                Regs.H = Sll_R(dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x35: //LD L, SLL (regs.IY+d)
                                Regs.L = Sll_R(dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x36: //SLL (regs.IY + d)
                                PokeByte(offset, Sll_R(dsp));
                                break;

                            case 0x37: //LD A, SLL (regs.IY+d)
                                Regs.A = Sll_R(dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x38: //LD B, SRL (regs.IY+d)
                                Regs.B = Srl_R(dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x39: //LD C, SRL (regs.IY+d)
                                Regs.C = Srl_R(dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x3A: //LD D, SRL (regs.IY+d)
                                Regs.D = Srl_R(dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x3B: //LD E, SRL (regs.IY+d)
                                Regs.E = Srl_R(dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x3C: //LD H, SRL (regs.IY+d)
                                Regs.H = Srl_R(dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x3D: //LD L, SRL (regs.IY+d)
                                Regs.L = Srl_R(dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x3E: //SRL (regs.IY + d)
                                PokeByte(offset, Srl_R(dsp));
                                break;

                            case 0x3F: //LD A, SRL (regs.IY+d)
                                Regs.A = Srl_R(dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x40: //BIT 0, (regs.IY + d)
                            case 0x41: //BIT 0, (regs.IY + d)
                            case 0x42: //BIT 0, (regs.IY + d)
                            case 0x43: //BIT 0, (regs.IY + d)
                            case 0x44: //BIT 0, (regs.IY + d)
                            case 0x45: //BIT 0, (regs.IY + d)
                            case 0x46: //BIT 0, (regs.IY + d)
                            case 0x47: //BIT 0, (regs.IY + d)
                                Bit_MemPtr(0, dsp);
                                break;

                            case 0x48: //BIT 1, (regs.IY + d)
                            case 0x49: //BIT 1, (regs.IY + d)
                            case 0x4A: //BIT 1, (regs.IY + d)
                            case 0x4B: //BIT 1, (regs.IY + d)
                            case 0x4C: //BIT 1, (regs.IY + d)
                            case 0x4D: //BIT 1, (regs.IY + d)
                            case 0x4E: //BIT 1, (regs.IY + d)
                            case 0x4F: //BIT 1, (regs.IY + d)
                                Bit_MemPtr(1, dsp);
                                break;

                            case 0x50: //BIT 2, (regs.IY + d)
                            case 0x51: //BIT 2, (regs.IY + d)
                            case 0x52: //BIT 2, (regs.IY + d)
                            case 0x53: //BIT 2, (regs.IY + d)
                            case 0x54: //BIT 2, (regs.IY + d)
                            case 0x55: //BIT 2, (regs.IY + d)
                            case 0x56: //BIT 2, (regs.IY + d)
                            case 0x57: //BIT 2, (regs.IY + d)
                                Bit_MemPtr(2, dsp);
                                break;

                            case 0x58: //BIT 3, (regs.IY + d)
                            case 0x59: //BIT 3, (regs.IY + d)
                            case 0x5A: //BIT 3, (regs.IY + d)
                            case 0x5B: //BIT 3, (regs.IY + d)
                            case 0x5C: //BIT 3, (regs.IY + d)
                            case 0x5D: //BIT 3, (regs.IY + d)
                            case 0x5E: //BIT 3, (regs.IY + d)
                            case 0x5F: //BIT 3, (regs.IY + d)
                                Bit_MemPtr(3, dsp);
                                break;

                            case 0x60: //BIT 4, (regs.IY + d)
                            case 0x61: //BIT 4, (regs.IY + d)
                            case 0x62: //BIT 4, (regs.IY + d)
                            case 0x63: //BIT 4, (regs.IY + d)
                            case 0x64: //BIT 4, (regs.IY + d)
                            case 0x65: //BIT 4, (regs.IY + d)
                            case 0x66: //BIT 4, (regs.IY + d)
                            case 0x67: //BIT 4, (regs.IY + d)
                                Bit_MemPtr(4, dsp);
                                break;

                            case 0x68: //BIT 5, (regs.IY + d)
                            case 0x69: //BIT 5, (regs.IY + d)
                            case 0x6A: //BIT 5, (regs.IY + d)
                            case 0x6B: //BIT 5, (regs.IY + d)
                            case 0x6C: //BIT 5, (regs.IY + d)
                            case 0x6D: //BIT 5, (regs.IY + d)
                            case 0x6E: //BIT 5, (regs.IY + d)
                            case 0x6F: //BIT 5, (regs.IY + d)
                                Bit_MemPtr(5, dsp);
                                break;

                            case 0x70: //BIT 6, (regs.IY + d)
                            case 0x71: //BIT 6, (regs.IY + d)
                            case 0x72: //BIT 6, (regs.IY + d)
                            case 0x73: //BIT 6, (regs.IY + d)
                            case 0x74: //BIT 6, (regs.IY + d)
                            case 0x75: //BIT 6, (regs.IY + d)
                            case 0x76: //BIT 6, (regs.IY + d)
                            case 0x77: //BIT 6, (regs.IY + d)
                                Bit_MemPtr(6, dsp);
                                break;

                            case 0x78: //BIT 7, (regs.IY + d)
                            case 0x79: //BIT 7, (regs.IY + d)
                            case 0x7A: //BIT 7, (regs.IY + d)
                            case 0x7B: //BIT 7, (regs.IY + d)
                            case 0x7C: //BIT 7, (regs.IY + d)
                            case 0x7D: //BIT 7, (regs.IY + d)
                            case 0x7E: //BIT 7, (regs.IY + d)
                            case 0x7F: //BIT 7, (regs.IY + d)
                                Bit_MemPtr(7, dsp);
                                break;

                            case 0x80: //LD B, RES 0, (regs.IY+d)
                                Regs.B = Res_R(0, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x81: //LD C, RES 0, (regs.IY+d)
                                Regs.C = Res_R(0, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x82: //LD D, RES 0, (regs.IY+d)
                                Regs.D = Res_R(0, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x83: //LD E, RES 0, (regs.IY+d)
                                Regs.E = Res_R(0, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x84: //LD H, RES 0, (regs.IY+d)
                                Regs.H = Res_R(0, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x85: //LD L, RES 0, (regs.IY+d)
                                Regs.L = Res_R(0, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x86: //RES 0, (regs.IY + d)
                                PokeByte(offset, Res_R(0, dsp));
                                break;

                            case 0x87: //LD A, RES 0, (regs.IY+d)
                                Regs.A = Res_R(0, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x88: //LD B, RES 1, (regs.IY+d)
                                Regs.B = Res_R(1, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x89: //LD C, RES 1, (regs.IY+d)
                                Regs.C = Res_R(1, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x8A: //LD D, RES 1, (regs.IY+d)
                                Regs.D = Res_R(1, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x8B: //LD E, RES 1, (regs.IY+d)
                                Regs.E = Res_R(1, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x8C: //LD H, RES 1, (regs.IY+d)
                                Regs.H = Res_R(1, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x8D: //LD L, RES 1, (regs.IY+d)
                                Regs.L = Res_R(1, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x8E: //RES 1, (regs.IY + d)
                                PokeByte(offset, Res_R(1, dsp));
                                break;

                            case 0x8F: //LD A, RES 1, (regs.IY+d)
                                Regs.A = Res_R(1, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x90: //LD B, RES 2, (regs.IY+d)
                                Regs.B = Res_R(2, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x91: //LD C, RES 2, (regs.IY+d)
                                Regs.C = Res_R(2, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x92: //LD D, RES 2, (regs.IY+d)
                                Regs.D = Res_R(2, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x93: //LD E, RES 2, (regs.IY+d)
                                Regs.E = Res_R(2, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x94: //LD H, RES 2, (regs.IY+d)
                                Regs.H = Res_R(2, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x95: //LD L, RES 2, (regs.IY+d)
                                Regs.L = Res_R(2, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x96: //RES 2, (regs.IY + d)
                                PokeByte(offset, Res_R(2, dsp));
                                break;

                            case 0x97: //LD A, RES 2, (regs.IY+d)
                                Regs.A = Res_R(2, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0x98: //LD B, RES 3, (regs.IY+d)
                                Regs.B = Res_R(3, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0x99: //LD C, RES 3, (regs.IY+d)
                                Regs.C = Res_R(3, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0x9A: //LD D, RES 3, (regs.IY+d)
                                Regs.D = Res_R(3, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0x9B: //LD E, RES 3, (regs.IY+d)
                                Regs.E = Res_R(3, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0x9C: //LD H, RES 3, (regs.IY+d)
                                Regs.H = Res_R(3, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0x9D: //LD L, RES 3, (regs.IY+d)
                                Regs.L = Res_R(3, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0x9E: //RES 3, (regs.IY + d)
                                PokeByte(offset, Res_R(3, dsp));
                                break;

                            case 0x9F: //LD A, RES 3, (regs.IY+d)
                                Regs.A = Res_R(3, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xA0: //LD B, RES 4, (regs.IY+d)
                                Regs.B = Res_R(4, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xA1: //LD C, RES 4, (regs.IY+d)
                                Regs.C = Res_R(4, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xA2: //LD D, RES 4, (regs.IY+d)
                                Regs.D = Res_R(4, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xA3: //LD E, RES 4, (regs.IY+d)
                                Regs.E = Res_R(4, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xA4: //LD H, RES 4, (regs.IY+d)
                                Regs.H = Res_R(4, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xA5: //LD L, RES 4, (regs.IY+d)
                                Regs.L = Res_R(4, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xA6: //RES 4, (regs.IY + d)
                                PokeByte(offset, Res_R(4, dsp));
                                break;

                            case 0xA7: //LD A, RES 4, (regs.IY+d)
                                Regs.A = Res_R(4, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xA8: //LD B, RES 5, (regs.IY+d)
                                Regs.B = Res_R(5, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xA9: //LD C, RES 5, (regs.IY+d)
                                Regs.C = Res_R(5, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xAA: //LD D, RES 5, (regs.IY+d)
                                Regs.D = Res_R(5, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xAB: //LD E, RES 5, (regs.IY+d)
                                Regs.E = Res_R(5, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xAC: //LD H, RES 5, (regs.IY+d)
                                Regs.H = Res_R(5, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xAD: //LD L, RES 5, (regs.IY+d)
                                Regs.L = Res_R(5, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xAE: //RES 5, (regs.IY + d)
                                PokeByte(offset, Res_R(5, dsp));
                                break;

                            case 0xAF: //LD A, RES 5, (regs.IY+d)
                                Regs.A = Res_R(5, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xB0: //LD B, RES 6, (regs.IY+d)
                                Regs.B = Res_R(6, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xB1: //LD C, RES 6, (regs.IY+d)
                                Regs.C = Res_R(6, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xB2: //LD D, RES 6, (regs.IY+d)
                                Regs.D = Res_R(6, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xB3: //LD E, RES 6, (regs.IY+d)
                                Regs.E = Res_R(6, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xB4: //LD H, RES 5, (regs.IY+d)
                                Regs.H = Res_R(6, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xB5: //LD L, RES 5, (regs.IY+d)
                                Regs.L = Res_R(6, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xB6: //RES 6, (regs.IY + d)
                                PokeByte(offset, Res_R(6, dsp));
                                break;

                            case 0xB7: //LD A, RES 5, (regs.IY+d)
                                Regs.A = Res_R(6, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xB8: //LD B, RES 7, (regs.IY+d)
                                Regs.B = Res_R(7, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xB9: //LD C, RES 7, (regs.IY+d)
                                Regs.C = Res_R(7, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xBA: //LD D, RES 7, (regs.IY+d)
                                Regs.D = Res_R(7, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xBB: //LD E, RES 7, (regs.IY+d)
                                Regs.E = Res_R(7, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xBC: //LD H, RES 7, (regs.IY+d)
                                Regs.H = Res_R(7, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xBD: //LD L, RES 7, (regs.IY+d)
                                Regs.L = Res_R(7, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xBE: //RES 7, (regs.IY + d)
                                PokeByte(offset, Res_R(7, dsp));
                                break;

                            case 0xBF: //LD A, RES 7, (regs.IY+d)
                                Regs.A = Res_R(7, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xC0: //LD B, SET 0, (regs.IY+d)
                                Regs.B = Set_R(0, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xC1: //LD C, SET 0, (regs.IY+d)
                                Regs.C = Set_R(0, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xC2: //LD D, SET 0, (regs.IY+d)
                                Regs.D = Set_R(0, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xC3: //LD E, SET 0, (regs.IY+d)
                                Regs.E = Set_R(0, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xC4: //LD H, SET 0, (regs.IY+d)
                                Regs.H = Set_R(0, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xC5: //LD L, SET 0, (regs.IY+d)
                                Regs.L = Set_R(0, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xC6: //SET 0, (regs.IY + d)
                                PokeByte(offset, Set_R(0, dsp));
                                break;

                            case 0xC7: //LD A, SET 0, (regs.IY+d)
                                Regs.A = Set_R(0, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xC8: //LD B, SET 1, (regs.IY+d)
                                Regs.B = Set_R(1, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xC9: //LD C, SET 0, (regs.IY+d)
                                Regs.C = Set_R(1, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xCA: //LD D, SET 1, (regs.IY+d)
                                Regs.D = Set_R(1, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xCB: //LD E, SET 1, (regs.IY+d)
                                Regs.E = Set_R(1, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xCC: //LD H, SET 1, (regs.IY+d)
                                Regs.H = Set_R(1, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xCD: //LD L, SET 1, (regs.IY+d)
                                Regs.L = Set_R(1, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xCE: //SET 1, (regs.IY + d)
                                PokeByte(offset, Set_R(1, dsp));
                                break;

                            case 0xCF: //LD A, SET 1, (regs.IY+d)
                                Regs.A = Set_R(1, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xD0: //LD B, SET 2, (regs.IY+d)
                                Regs.B = Set_R(2, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xD1: //LD C, SET 2, (regs.IY+d)
                                Regs.C = Set_R(2, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xD2: //LD D, SET 2, (regs.IY+d)
                                Regs.D = Set_R(2, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xD3: //LD E, SET 2, (regs.IY+d)
                                Regs.E = Set_R(2, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xD4: //LD H, SET 21, (regs.IY+d)
                                Regs.H = Set_R(2, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xD5: //LD L, SET 2, (regs.IY+d)
                                Regs.L = Set_R(2, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xD6: //SET 2, (regs.IY + d)
                                PokeByte(offset, Set_R(2, dsp));
                                break;

                            case 0xD7: //LD A, SET 2, (regs.IY+d)
                                Regs.A = Set_R(2, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xD8: //LD B, SET 3, (regs.IY+d)
                                Regs.B = Set_R(3, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xD9: //LD C, SET 3, (regs.IY+d)
                                Regs.C = Set_R(3, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xDA: //LD D, SET 3, (regs.IY+d)
                                Regs.D = Set_R(3, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xDB: //LD E, SET 3, (regs.IY+d)
                                Regs.E = Set_R(3, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xDC: //LD H, SET 21, (regs.IY+d)
                                Regs.H = Set_R(3, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xDD: //LD L, SET 3, (regs.IY+d)
                                Regs.L = Set_R(3, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xDE: //SET 3, (regs.IY + d)
                                PokeByte(offset, Set_R(3, dsp));
                                break;

                            case 0xDF: //LD A, SET 3, (regs.IY+d)
                                Regs.A = Set_R(3, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xE0: //LD B, SET 4, (regs.IY+d)
                                Regs.B = Set_R(4, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xE1: //LD C, SET 4, (regs.IY+d)
                                Regs.C = Set_R(4, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xE2: //LD D, SET 4, (regs.IY+d)
                                Regs.D = Set_R(4, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xE3: //LD E, SET 4, (regs.IY+d)
                                Regs.E = Set_R(4, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xE4: //LD H, SET 4, (regs.IY+d)
                                Regs.H = Set_R(4, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xE5: //LD L, SET 3, (regs.IY+d)
                                Regs.L = Set_R(4, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xE6: //SET 4, (regs.IY + d)
                                PokeByte(offset, Set_R(4, dsp));
                                break;

                            case 0xE7: //LD A, SET 4, (regs.IY+d)
                                Regs.A = Set_R(4, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xE8: //LD B, SET 5, (regs.IY+d)
                                Regs.B = Set_R(5, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xE9: //LD C, SET 5, (regs.IY+d)
                                Regs.C = Set_R(5, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xEA: //LD D, SET 5, (regs.IY+d)
                                Regs.D = Set_R(5, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xEB: //LD E, SET 5, (regs.IY+d)
                                Regs.E = Set_R(5, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xEC: //LD H, SET 5, (regs.IY+d)
                                Regs.H = Set_R(5, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xED: //LD L, SET 5, (regs.IY+d)
                                Regs.L = Set_R(5, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xEE: //SET 5, (regs.IY + d)
                                PokeByte(offset, Set_R(5, dsp));
                                break;

                            case 0xEF: //LD A, SET 5, (regs.IY+d)
                                Regs.A = Set_R(5, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xF0: //LD B, SET 6, (regs.IY+d)
                                Regs.B = Set_R(6, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xF1: //LD C, SET 6, (regs.IY+d)
                                Regs.C = Set_R(6, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xF2: //LD D, SET 6, (regs.IY+d)
                                Regs.D = Set_R(6, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xF3: //LD E, SET 6, (regs.IY+d)
                                Regs.E = Set_R(6, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xF4: //LD H, SET 6, (regs.IY+d)
                                Regs.H = Set_R(6, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xF5: //LD L, SET 6, (regs.IY+d)
                                Regs.L = Set_R(6, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xF6: //SET 6, (regs.IY + d)
                                PokeByte(offset, Set_R(6, dsp));
                                break;

                            case 0xF7: //LD A, SET 6, (regs.IY+d)
                                Regs.A = Set_R(6, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            case 0xF8: //LD B, SET 7, (regs.IY+d)
                                Regs.B = Set_R(7, dsp);
                                PokeByte(offset, Regs.B);
                                break;

                            case 0xF9: //LD C, SET 7, (regs.IY+d)
                                Regs.C = Set_R(7, dsp);
                                PokeByte(offset, Regs.C);
                                break;

                            case 0xFA: //LD D, SET 7, (regs.IY+d)
                                Regs.D = Set_R(7, dsp);
                                PokeByte(offset, Regs.D);
                                break;

                            case 0xFB: //LD E, SET 7, (regs.IY+d)
                                Regs.E = Set_R(7, dsp);
                                PokeByte(offset, Regs.E);
                                break;

                            case 0xFC: //LD H, SET 7, (regs.IY+d)
                                Regs.H = Set_R(7, dsp);
                                PokeByte(offset, Regs.H);
                                break;

                            case 0xFD: //LD L, SET 7, (regs.IY+d)
                                Regs.L = Set_R(7, dsp);
                                PokeByte(offset, Regs.L);
                                break;

                            case 0xFE: //SET 7, (regs.IY + d)
                                PokeByte(offset, Set_R(7, dsp));
                                break;

                            case 0xFF: //LD A, SET 7, (regs.IY + D)
                                Regs.A = Set_R(7, dsp);
                                PokeByte(offset, Regs.A);
                                break;

                            default:
                                var msg = "ERROR: Could not handle FDCB " + opcode;
                                Debug.WriteLine(msg);
                                break;
                        }
                        break;
                    }

                    #endregion

                    #region Pop/Push instructions

                    case 0xE1: //POP regs.IY
                        Regs.Iy = PopStack();
                        break;

                    case 0xE5: //PUSH regs.IY
                        Contend(Regs.Ir, 1, 1);
                        PushStack(Regs.Iy);
                        break;

                    #endregion

                    #region Exchange instruction

                    case 0xE3: //EX (regs.SP), regs.IY
                    {
                        _addr = PeekWord(Regs.Sp);
                        Contend(Regs.Sp + 1, 1, 1);
                        PokeByte((ushort)(Regs.Sp + 1), (byte)(Regs.Iy >> 8));
                        PokeByte(Regs.Sp, (byte)(Regs.Iy & 0xff));
                        Contend(Regs.Sp, 1, 2);
                        Regs.Iy = _addr;
                        Regs.MemPtr = Regs.Iy;
                        break;
                    }

                    #endregion

                    #region Jump instruction

                    case 0xE9: //JP (regs.IY)
                        Regs.Pc = Regs.Iy;
                        break;

                    #endregion

                    default:
                        //According to Sean's doc: http://z80.info/z80sean.txt
                        //If a DDxx or FDxx instruction is not listed, it should operate as
                        //without the DD or FD prefix, and the DD or FD prefix itself should
                        //operate as a NOP.
                        Execute(opcode); //Try and execute it as a normal instruction then
                        break;
                }
                break;

            #endregion

        }
    }

    #region Flag manipulation

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetCarry(bool val)
    {
        if (val)
        {
            Regs.F |= BitFCarry;
        }
        else
        {
            Regs.F &= ~BitFCarry & 0xff;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetNeg(bool val)
    {
        if (val)
        {
            Regs.F |= BitFNeg;
        }
        else
        {
            Regs.F &= ~BitFNeg & 0xff;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetParity(byte val)
    {
        if (val > 0)
        {
            Regs.F |= BitFParity;
        }
        else
        {
            Regs.F &= ~BitFParity & 0xff;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetParity(bool val)
    {
        if (val)
        {
            Regs.F |= BitFParity;
        }
        else
        {
            Regs.F &= ~BitFParity & 0xff;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetHalf(bool val)
    {
        if (val)
        {
            Regs.F |= BitFHalf;
        }
        else
        {
            Regs.F &= ~BitFHalf & 0xff;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetZero(bool val)
    {
        if (val)
        {
            Regs.F |= BitFZero;
        }
        else
        {
            Regs.F &= ~BitFZero & 0xff;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetSign(bool val)
    {
        if (val)
        {
            Regs.F |= BitFSign;
        }
        else
        {
            Regs.F &= ~BitFSign & 0xff;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetF3(bool val)
    {
        if (val)
        {
            Regs.F |= BitF3;
        }
        else
        {
            Regs.F &= ~BitF3 & 0xff;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetF5(bool val)
    {
        if (val)
        {
            Regs.F |= BitF5;
        }
        else
        {
            Regs.F &= ~BitF5 & 0xff;
        }
    }

    #endregion Flag manipulation

}