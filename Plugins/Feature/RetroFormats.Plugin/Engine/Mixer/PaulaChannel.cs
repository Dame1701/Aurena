// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Interfaces.Channels;

namespace RetroFormats.Plugin.Engine.Mixer;

/// <summary>
///     An Amiga Paula voice for <c>VirtualChannelType.Paula</c> agents (TFMX, Voodoo Supreme Synthesizer), played
///     through a mixer <see cref="Channel" />. Paula's sample registers are double-buffered: address and length
///     writes are latched and only take effect when DMA is switched on, or when the playing buffer runs out and the
///     mixer raises the end-of-buffer interrupt (<see cref="DefaultInterruptHandler" />). Period, volume and panning
///     go straight to the channel, as they do on the hardware. Mirrors NostalgicPlayer.Library's PaulaChannel, minus
///     its visualiser reporting, which Aurena does not use.
/// </summary>
internal sealed class PaulaChannel : IPaulaChannel
{
    private readonly Channel _channel;

    private bool _dmaEnabled;

    private short _currentNumber;
    private Array? _currentSample;
    private uint _currentOffset;
    private uint _currentLength;

    private short _latchedNumber;
    private Array? _latchedSample;
    private uint _latchedOffset;
    private uint _latchedLength;

    public PaulaChannel(Channel channel)
    {
        _channel = channel;
        Interrupt = DefaultInterruptHandler;

        // Read Interrupt at call time rather than capturing it: agents replace it with their own handler.
        _channel.Interrupt = () => Interrupt();
    }

    public IPaulaChannel.InterruptHandler Interrupt { get; set; }

    public void SetAddress(short sampleNumber, Array sampleData, uint startOffset)
    {
        ArgumentNullException.ThrowIfNull(sampleData);
        if (sampleData.GetType() != typeof(sbyte[]) && sampleData.GetType() != typeof(byte[]))
        {
            throw new ArgumentException(@"Type of array must be either sbyte[] or byte[]", nameof(sampleData));
        }

        if (startOffset >= sampleData.Length)
        {
            throw new ArgumentException(@"startOffset is bigger than sample array", nameof(startOffset));
        }

        _latchedNumber = sampleNumber != -1 ? sampleNumber : _currentNumber;
        _latchedSample = sampleData;
        _latchedOffset = startOffset;
    }

    public void SetLength(ushort length)
    {
        if (length == 0)
        {
            throw new ArgumentException(@"Length may not be zero", nameof(length));
        }

        // Paula counts in words.
        _latchedLength = length * 2U;
    }

    public void SetPeriod(ushort period)
        => _channel.SetAmigaPeriod(period);

    public void SetVolume(ushort volume)
        => _channel.SetAmigaVolume(volume);

    public void SetPanning(ushort pan)
        => _channel.SetPanning(pan);

    public void SetDma(bool enabled)
    {
        if (enabled && !_dmaEnabled)
        {
            LatchRegisters();

            if (_currentSample != null && _currentLength > 0)
            {
                // A tune may program a length running past the end of its sample data (the hardware would just
                // read on); clamp it the way the mixer clamps a buffer handed back by the interrupt.
                var length = Math.Min(_currentLength, (uint)(_currentSample.Length - _currentOffset));
                _channel.PlaySample(_currentNumber, _currentSample, _currentOffset, length);
            }
        }
        else if (!enabled && _dmaEnabled)
        {
            _channel.Mute();
        }

        _dmaEnabled = enabled;
    }

    // Only feeds NostalgicPlayer's channel visualisers, which Aurena does not have.
    public void SetNoteKicked()
    {
    }

    public InterruptResult? DefaultInterruptHandler()
    {
        if (!_dmaEnabled)
        {
            return null;
        }

        LatchRegisters();

        return new InterruptResult
        {
            NewSampleAddress = _currentSample,
            StartOffset = _currentOffset,
            Length = _currentLength
        };
    }

    private void LatchRegisters()
    {
        _currentNumber = _latchedNumber;
        _currentSample = _latchedSample;
        _currentOffset = _latchedOffset;
        _currentLength = _latchedLength;
    }
}
