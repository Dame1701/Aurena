// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Encoding;

/// <summary>
///     Marker interface implemented by every format-specific settings ViewModel.
///     The concrete type is resolved at runtime via <see cref="IEncodingFormatDescriptor" />.
/// </summary>
internal interface IFormatSettingsViewModel;