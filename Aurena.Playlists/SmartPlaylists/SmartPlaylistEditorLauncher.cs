// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Playlists.SmartPlaylists;

// Builds the editor view model, populates it from the (optional) existing query, shows the modal dialog,
// and hands back the result. Keeps all the internal editor types behind a public seam.
internal sealed class SmartPlaylistEditorLauncher(Func<SmartPlaylistEditorViewModel> editorFactory)
    : ISmartPlaylistEditorLauncher
{
    public async Task<SmartPlaylistEditResult?> LaunchAsync(string name, string? definitionJson)
    {
        var editor = editorFactory();
        await editor.InitialiseAsync(name, SmartPlaylistSerializer.Deserialize(definitionJson));

        return await SmartPlaylistDialog.ShowAsync(editor)
            ? new SmartPlaylistEditResult(editor.Name, editor.BuildDefinitionJson())
            : null;
    }
}
