// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Ripper.Plugin.Formats;

/// <summary>
///     Marker interface implemented by every format-specific settings ViewModel.
///     The concrete type is resolved at runtime via <see cref="IEncodingFormatDescriptor" />.
/// </summary>
public interface IFormatSettingsViewModel;
