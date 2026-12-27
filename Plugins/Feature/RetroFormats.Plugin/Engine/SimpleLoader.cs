// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Interfaces.Agents.Players;
using Polycode.NostalgicPlayer.Kit.Streams;

namespace RetroFormats.Plugin.Engine;

internal sealed class SimpleLoader(string filePath) : ILoader
{
    public string FullPath => filePath;
    public long ModuleSize => new FileInfo(filePath).Length;
    public long CrunchedSize => 0;
    public string[]? DecruncherAlgorithms => null;

    public Stream OpenFile()
        => new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);

    public IEnumerable<string> GetPossibleFileNames(string newExtension)
        =>
            [Path.ChangeExtension(filePath, newExtension)];

    public ModuleStream? OpenExtraFileByExtension(string newExtension, bool addSize = true)
    {
        var path = Path.ChangeExtension(filePath, newExtension);
        if (!File.Exists(path))
        {
            return null;
        }

        return new ModuleStream(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read), false);
    }

    public ModuleStream? OpenExtraFileByFileName(string fullFileName, bool addSize)
    {
        if (!File.Exists(fullFileName))
        {
            return null;
        }

        return new ModuleStream(new FileStream(fullFileName, FileMode.Open, FileAccess.Read, FileShare.Read), false);
    }

    public ModuleStream? TryOpenExternalFileInInstruments(string externalFileName, out string usedDirectoryName)
    {
        usedDirectoryName = string.Empty;
        return null;
    }

    public ModuleStream? TryOpenExternalFile(string externalDirectoryName, string externalFileName,
        out string usedDirectoryName)
    {
        usedDirectoryName = string.Empty;
        return null;
    }

    public void AddSizes()
    {
    }

    public void Dispose()
    {
    }
}