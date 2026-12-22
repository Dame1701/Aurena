// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Encoding;

/// <summary>
///     The one place a format is turned into its descriptor.
///     No fallback, deliberately: a missing descriptor means the requested format cannot be honoured at all,
///     and any substitute (another format, a guessed extension) would hand someone bytes that disagree with
///     what they asked for. Unreachable while every <see cref="EncodingFormat" /> has a registered descriptor;
///     it fires if a format is ever added without one.
/// </summary>
internal sealed class EncodingFormats(IEnumerable<IEncodingFormatDescriptor> descriptors)
{
    public IReadOnlyList<IEncodingFormatDescriptor> All { get; } = descriptors.ToList();

    public IEncodingFormatDescriptor For(EncodingFormat format) =>
        All.FirstOrDefault(d => d.Format == format)
        ?? throw new InvalidOperationException($"No encoding format descriptor is registered for {format}.");
}
