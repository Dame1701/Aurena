// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI;
using Gst;

namespace AudioTransformation.Plugin.Encoding;

/// <summary>
///     Describes a single encoding format (MP3, FLAC, …).
///     Implement this interface and drop the class anywhere in this assembly —
///     <see cref="RegisterPlugin" /> discovers all implementations by reflection.
/// </summary>
internal interface IEncodingFormatDescriptor
{
    /// <summary>Enum value used for persistence (database + <see cref="EncodingProfileItem.Format" />).</summary>
    EncodingFormat Format { get; }

    /// <summary>Human-readable label shown in the format selector, e.g. "MP3".</summary>
    string DisplayName { get; }

    /// <summary>File extension for ripped output files, without the dot, e.g. "mp3".</summary>
    string FileExtension { get; }

    /// <summary>Concrete type of the settings ViewModel (used for DataTemplate registration).</summary>
    Type ViewModelType { get; }

    /// <summary>Concrete type of the settings View UserControl (used for DataTemplate registration).</summary>
    Type ViewType { get; }

    // ── Settings ViewModel lifecycle ─────────────────────────────────────────

    /// <summary>Creates a new settings ViewModel populated with default values.</summary>
    IFormatSettingsViewModel CreateDefaultViewModel();

    /// <summary>Populates <paramref name="vm" /> from the JSON <paramref name="data" /> string.</summary>
    void PopulateViewModel(IFormatSettingsViewModel vm, string data);

    /// <summary>Serialises <paramref name="vm" /> back to a JSON string for persistence.</summary>
    string SerializeViewModel(IFormatSettingsViewModel vm);

    /// <summary>Returns the JSON default-settings string used when creating a new profile.</summary>
    string CreateDefaultData();

    // ── GStreamer encoder ─────────────────────────────────────────────────────

    /// <summary>
    ///     Builds and configures the GStreamer encoder element for this format,
    ///     applying the settings stored in <paramref name="data" />.
    /// </summary>
    Element BuildGStreamerEncoder(string data);
}