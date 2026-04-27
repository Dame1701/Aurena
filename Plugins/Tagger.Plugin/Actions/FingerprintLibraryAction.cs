// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI;
using Material.Icons;
using Tagger.Plugin.Settings;
using Tagger.Plugin.UI;

namespace Tagger.Plugin.Actions;

public class FingerprintLibraryAction(TaggerViewModel taggerViewModel, TaggerSettings settings) : ILibraryScanAction
{
    public string Label => "Fingerprint Library";
    public string ToolTip => "Fingerprint all media pools and update tags from MusicBrainz";
    public MaterialIconKind Icon => MaterialIconKind.Fingerprint;

    public Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(settings.AcoustIdApiKey))
            return Task.CompletedTask;

        taggerViewModel.StartLibraryScan();
        return Task.CompletedTask;
    }
}
