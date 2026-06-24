// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
//  Based on NostalgicPlayer source (NostalgicPlayer license applies).
// --------------------------------------------------------------

using System.Runtime.InteropServices;

namespace RetroFormats.Plugin.Engine.Mixer;

internal static class SampleHelper
{
    public static Span<sbyte> ConvertSampleTypeTo8Bit(Array sample, uint offset)
    {
        var type = sample.GetType().GetElementType();

        if (type == typeof(sbyte))
        {
            return ((sbyte[])sample).AsSpan((int)offset);
        }

        if (type == typeof(short))
        {
            return MemoryMarshal.Cast<short, sbyte>(((short[])sample).AsSpan()).Slice((int)offset);
        }

        return MemoryMarshal.Cast<byte, sbyte>(((byte[])sample).AsSpan()).Slice((int)offset);
    }

    public static Span<short> ConvertSampleTypeTo16Bit(Array sample, uint offset)
    {
        var type = sample.GetType().GetElementType();

        if (type == typeof(short))
        {
            return ((short[])sample).AsSpan((int)offset);
        }

        if (type == typeof(sbyte))
        {
            return MemoryMarshal.Cast<sbyte, short>(((sbyte[])sample).AsSpan()).Slice((int)offset);
        }

        return MemoryMarshal.Cast<byte, short>(((byte[])sample).AsSpan()).Slice((int)offset);
    }
}