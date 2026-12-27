// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core;
using Aurena.Core.Skins;
using Aurena.UI.Editors;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.Logging;

namespace Aurena.Skins;

/// <summary>
///     Coordinates skinning: keeps the catalogue of available skins, resolves a named skin's <c>skin.json</c>
///     from <see cref="AurenaPaths.SkinsDirectory" />, and exposes the applied skin's layout/appearance state
///     to the shell. The pixel-level work of applying a definition to the live Application lives in
///     <see cref="SkinApplier" />; live-reload folder watching lives in <see cref="SkinFolderWatcher" />.
/// </summary>
internal sealed class SkinService : ISkinService, IDisposable
{
    private const string DefaultSkinName = "Default";

    // Each skin is a folder under SkinsDirectory holding this manifest plus its assets (fonts/, textures/).
    private const string ManifestFileName = "skin.json";

    // A colour override written as this literal (case-insensitive) resolves to the live accent colour.
    private const string AccentLabel = "accent";

    // The manifest format this service understands; a skin declaring a higher version is applied best-effort
    // (unknown fields are ignored) with a warning, rather than rejected.
    private const int SupportedSchemaVersion = 1;

    private readonly SkinApplier _applier;
    private readonly ILogger<SkinService> _logger;
    private readonly SkinFolderWatcher _watcher;

    private List<string> _available = [DefaultSkinName];

    public SkinService(ILoggerFactory loggerFactory, IDispatcher dispatcher)
    {
        _logger = loggerFactory.CreateLogger<SkinService>();
        _applier = new SkinApplier(loggerFactory.CreateLogger<SkinApplier>());
        _watcher = new SkinFolderWatcher(dispatcher, Rescan, loggerFactory.CreateLogger<SkinFolderWatcher>());
        RefreshAvailableSkins();
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _applier.Dispose();
    }

    public IReadOnlyList<string> AvailableSkins => _available;

    public string? ActiveSkinName { get; private set; }

    public bool TransportAtTop { get; private set; }

    public bool EditorOnRight { get; private set; }

    public double? CollapsedEditorWidth { get; private set; }

    public double SkinUiScale { get; private set; } = 1.0;

    public Color? SkinAccent { get; private set; }

    public bool SkinSupportsLight { get; private set; } = true;

    public bool SkinSupportsDark { get; private set; } = true;

    public SkinLoadError? LastError { get; private set; }

    public event EventHandler? SkinChanged;

    public event EventHandler? AvailableSkinsChanged;

    public void RefreshAvailableSkins()
    {
        try
        {
            _available = ListSkins(AurenaPaths.SkinsDirectory);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to enumerate skins in {Directory}", AurenaPaths.SkinsDirectory);
            _available = [DefaultSkinName];
        }
    }

    // The picker's entries: Default first, then every folder holding a manifest in alphabetical order (the file
    // system returns folders in no particular order). Pure file work, so it is unit tested directly against a
    // temp skins folder.
    internal static List<string> ListSkins(string skinsDirectory)
    {
        if (!Directory.Exists(skinsDirectory))
        {
            return [DefaultSkinName];
        }

        var skins = Directory.EnumerateDirectories(skinsDirectory)
            .Where(dir => File.Exists(Path.Combine(dir, ManifestFileName)))
            .Select(dir => Path.GetFileName(dir))
            .Order(StringComparer.CurrentCultureIgnoreCase);

        return [DefaultSkinName, ..skins];
    }

    public int ResetBundledSkins()
    {
        var restored = StartupBootstrap.ResetBundledSkins();
        RefreshAvailableSkins();

        // If the active skin is one of the restored built-ins, its files just reverted on disk, so reload it to
        // drop any live edits. A Default or user-authored skin is untouched, so leave it applied as-is.
        if (ActiveSkinName is { } active && restored.Contains(active))
        {
            Apply(active);
        }

        return restored.Count;
    }

    public void Apply(string? skinName)
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        if (string.IsNullOrEmpty(skinName) || string.Equals(skinName, DefaultSkinName, StringComparison.Ordinal))
        {
            LastError = null;
            ApplyResolved(app, null, DefaultSkinName, null);
            return;
        }

        var (outcome, definition, error) = ResolveSkin(AurenaPaths.SkinsDirectory, skinName);
        switch (outcome)
        {
            case SkinLoadOutcome.Missing:
                // The skin's folder/manifest is gone (e.g. an imported skin the user deleted on disk). There is
                // nothing to apply and nothing the user did wrong, so fall back to the built-in Default
                // appearance rather than stranding them on a broken skin with a manifest error.
                _logger.LogInformation("Skin '{Skin}' is no longer present; falling back to Default", skinName);
                LastError = null;
                ApplyResolved(app, null, DefaultSkinName, null);
                return;

            case SkinLoadOutcome.Malformed:
                // A malformed manifest applies nothing (no half-applied state); the located error lets the
                // Appearance editor point the author at the exact line/column/path.
                _logger.LogError("Failed to load skin '{Skin}'; keeping defaults: {Error}", skinName, error!.Message);
                LastError = error;
                ApplyResolved(app, null, skinName, null);
                return;

            default:
                LastError = null;
                WarnOnUnsupportedSchema(skinName, definition);
                ApplyResolved(app, definition, skinName,
                    definition is null ? null : Path.Combine(AurenaPaths.SkinsDirectory, skinName));
                return;
        }
    }

    // Live reload is an authoring aid, off by default and never persisted — a toggle in the Appearance editor
    // turns it on for the session. Only while on do we hold an inotify watch on the skins folder.
    public void SetLiveReloadEnabled(bool enabled) => _watcher.SetEnabled(enabled);

    /// <summary>
    ///     Re-applies the active skin's colour overrides on top of a freshly-set accent. "accent"-labelled
    ///     values resolve to <paramref name="accent" /> so they track the live accent without re-parsing.
    /// </summary>
    public void ReapplyOverlay(Color accent)
    {
        if (Application.Current is { } app)
        {
            _applier.ReapplyOverlay(app, accent);
        }
    }

    // Applies a resolved definition through the applier, then adopts the layout/appearance state it derived and
    // announces the change. ActiveSkinName is null for the built-in Default (definition is null).
    private void ApplyResolved(Application app, SkinDefinition? definition, string skinName, string? skinFolder)
    {
        var result = _applier.Apply(app, definition, skinFolder);
        TransportAtTop = result.TransportAtTop;
        EditorOnRight = result.EditorOnRight;
        CollapsedEditorWidth = result.CollapsedEditorWidth;
        SkinUiScale = result.SkinUiScale;
        SkinAccent = result.SkinAccent;
        SkinSupportsLight = result.SkinSupportsLight;
        SkinSupportsDark = result.SkinSupportsDark;
        ActiveSkinName = definition is null ? null : skinName;
        SkinChanged?.Invoke(this, EventArgs.Empty);
    }

    // Reads a skin's manifest from its folder and classifies the result: Loaded with the parsed definition,
    // Missing when the folder/manifest is absent (the skin was removed on disk — the caller falls back to
    // Default), or Malformed with a located error when the JSON is invalid. Pure file/JSON work, so it is unit
    // tested directly against a temp skins folder.
    internal static (SkinLoadOutcome Outcome, SkinDefinition? Definition, SkinLoadError? Error) ResolveSkin(
        string skinsDirectory, string skinName)
    {
        var path = Path.Combine(skinsDirectory, skinName, ManifestFileName);
        if (!File.Exists(path))
        {
            return (SkinLoadOutcome.Missing, null, null);
        }

        try
        {
            var definition = JsonSerializer.Deserialize(File.ReadAllText(path), SkinJsonContext.Default.SkinDefinition);
            return (SkinLoadOutcome.Loaded, definition, null);
        }
        catch (JsonException ex)
        {
            return (SkinLoadOutcome.Malformed, null,
                new SkinLoadError(skinName, ex.Message, ex.LineNumber, ex.BytePositionInLine, ex.Path, DateTimeOffset.Now));
        }
        catch (Exception ex)
        {
            return (SkinLoadOutcome.Malformed, null,
                new SkinLoadError(skinName, ex.Message, null, null, null, DateTimeOffset.Now));
        }
    }

    /// <summary>
    ///     Resolves a skin colour value to a <see cref="Color" />: the literal "accent" (case-insensitive)
    ///     yields the live <paramref name="accent" />; anything else is parsed as a hex colour.
    /// </summary>
    internal static bool TryResolveColour(string? value, Color accent, out Color color)
    {
        if (string.Equals(value, AccentLabel, StringComparison.OrdinalIgnoreCase))
        {
            color = accent;
            return true;
        }

        return Color.TryParse(value, out color);
    }

    private void WarnOnUnsupportedSchema(string skinName, SkinDefinition? definition)
    {
        if (definition is { SchemaVersion: > SupportedSchemaVersion })
        {
            _logger.LogWarning(
                "Skin '{Skin}' declares schemaVersion {Version}, newer than supported {Supported}; unknown fields are ignored",
                skinName, definition.SchemaVersion, SupportedSchemaVersion);
        }
    }

    // Runs on the UI thread (the Refresh button, or posted by the watcher's debounce): refresh the picker, then
    // re-apply the active skin so an in-place edit repaints. Idempotent — re-applying identical values is a
    // no-op mutation.
    public void Rescan()
    {
        RefreshAvailableSkins();
        AvailableSkinsChanged?.Invoke(this, EventArgs.Empty);
        if (ActiveSkinName is { } name)
        {
            Apply(name);
        }

        ForceFullRelayout();
    }

    // A DynamicResource font-size edit re-measures each TextBlock, but the virtualized media grids
    // (ItemsRepeater + UniformGridLayout) keep their realized items' cached slot size until re-realized, so a
    // grown caption clips until you switch tabs. Live reload is an authoring aid, so after an edit just force a
    // full measure/arrange pass over every open window and let the edit reflow immediately. Heavy, but it only
    // runs while live reload is on.
    private static void ForceFullRelayout()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        foreach (var window in desktop.Windows)
        {
            foreach (var layoutable in window.GetVisualDescendants().OfType<Layoutable>())
            {
                layoutable.InvalidateMeasure();
                layoutable.InvalidateArrange();
            }
        }
    }
}

// How a skin's manifest resolved: applied, absent (fall back to Default), or present but invalid.
internal enum SkinLoadOutcome
{
    Loaded,
    Missing,
    Malformed
}