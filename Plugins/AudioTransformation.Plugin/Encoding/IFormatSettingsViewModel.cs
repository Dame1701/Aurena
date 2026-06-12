// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace AudioTransformation.Plugin.Encoding;

/// <summary>
///     Marker interface implemented by every format-specific settings ViewModel.
///     The concrete type is resolved at runtime via <see cref="IEncodingFormatDescriptor" />.
/// </summary>
internal interface IFormatSettingsViewModel;