// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Platforms;
using Polycode.NostalgicPlayer.Agent.Player.Asap;
using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Polycode.NostalgicPlayer.Agent.Player.HivelyTracker;
using Polycode.NostalgicPlayer.Agent.Player.ModTracker;
using Polycode.NostalgicPlayer.Agent.Player.SidPlay;
using Polycode.NostalgicPlayer.Agent.Player.Tfmx;
using Polycode.NostalgicPlayer.Agent.Player.Xmp;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Interfaces;
using Polycode.NostalgicPlayer.Kit.Streams;
using Polycode.NostalgicPlayer.Ports.LibXmp;
using RetroFormats.Plugin.Engine;

namespace RetroFormats.Plugin.Registry;

internal sealed class RetroAgentRegistry
{
    private static readonly HashSet<string> XmpExtensions =
        new(new Xmp().FileExtensions, StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> ModTrackerExtensions =
        new(new ModTracker().FileExtensions, StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> ModTrackerOnlyExtensions =
        new(ModTrackerExtensions.Except(XmpExtensions, StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> SidExtensions =
        new(["sid", "c64", "mus", "str", "prg"], StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> HivelyExtensions =
        new(["ahx", "thx", "hvl"], StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> TfmxExtensions =
        new(new Tfmx().FileExtensions, StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> AyExtensions =
        new(["ay"], StringComparer.OrdinalIgnoreCase);

    // Atari 8-bit POKEY formats (SAP + the native composers). Self-contained modules only; the companion-file
    // variants (md1/md2 + .d8/.d15 sample files) are deferred until the extra-files loader is wired.
    private static readonly HashSet<string> AsapExtensions =
        new(["sap", "cmc", "cm3", "cmr", "cms", "dmc", "dlt", "mpt", "mpd", "rmt", "tmc", "tm8", "tm2", "fc"],
            StringComparer.OrdinalIgnoreCase);

    public IReadOnlySet<string> Extensions { get; } = new HashSet<string>(
        XmpExtensions
            .Concat(ModTrackerExtensions)
            .Concat(SidExtensions)
            .Concat(HivelyExtensions)
            .Concat(TfmxExtensions)
            .Concat(AyExtensions)
            .Concat(AsapExtensions),
        StringComparer.OrdinalIgnoreCase);

    // The machine a file targets, derived purely from its format — the cheap, at-scan classification that
    // reuses the same extension groupings CreateAgent routes on, so the two never drift. SID formats are the
    // C64, the tracker families are the Amiga; the multi-platform Xmp-only formats (s3m/it/xm) stay Unknown
    // rather than assert a machine we can't be sure of. ".ay" is Unknown here too — Spectrum vs Amstrad CPC
    // isn't in the format, only in the replay code, so the scanner resolves it via AyMachineDetector. ASAP
    // formats are the Atari 8-bit, but ComputerPlatform has no such value yet, so they also stay Unknown until
    // an Atari8Bit member is added.
    public ComputerPlatform PlatformForExtension(string filePath)
    {
        var ext = Path.GetExtension(filePath).TrimStart('.').ToLowerInvariant();

        if (SidExtensions.Contains(ext))
        {
            return ComputerPlatform.C64;
        }

        if (HivelyExtensions.Contains(ext) || TfmxExtensions.Contains(ext) || ModTrackerExtensions.Contains(ext))
        {
            return ComputerPlatform.Amiga;
        }

        return ComputerPlatform.Unknown;
    }

    public IModulePlayerAgent? CreateAgent(string filePath)
    {
        var ext = Path.GetExtension(filePath).TrimStart('.').ToLowerInvariant();

        if (ModTrackerOnlyExtensions.Contains(ext))
        {
            return CreateModTrackerAgent(filePath);
        }

        if (XmpExtensions.Contains(ext))
        {
            var agent = CreateXmpAgent(filePath);
            if (agent != null)
            {
                return agent;
            }

            if (ModTrackerExtensions.Contains(ext))
            {
                return CreateModTrackerAgent(filePath);
            }

            return null;
        }

        if (SidExtensions.Contains(ext))
        {
            return CreateSidAgent(filePath);
        }

        if (HivelyExtensions.Contains(ext))
        {
            return CreateHivelyAgent(filePath);
        }

        if (TfmxExtensions.Contains(ext))
        {
            return CreateTfmxAgent(filePath);
        }

        if (AyExtensions.Contains(ext))
        {
            return CreateAyAgent(filePath);
        }

        if (AsapExtensions.Contains(ext))
        {
            return CreateAsapAgent(filePath);
        }

        return null;
    }

    private static IModulePlayerAgent? CreateAsapAgent(string filePath)
    {
        using var loader = new SimpleLoader(filePath);
        using var stream = loader.OpenFile();
        var moduleStream = new ModuleStream(stream, false);
        var fileInfo = new PlayerFileInfo(filePath, moduleStream, loader);

        var agent = (IModulePlayerAgent)new Asap(NostalgicPlayerBootstrap.AgentWorkerFactory).CreateInstance(Guid.Empty);
        return agent.Identify(fileInfo) == AgentResult.Ok ? agent : null;
    }

    private static IModulePlayerAgent? CreateAyAgent(string filePath)
    {
        using var loader = new SimpleLoader(filePath);
        using var stream = loader.OpenFile();
        var moduleStream = new ModuleStream(stream, false);
        var fileInfo = new PlayerFileInfo(filePath, moduleStream, loader);

        var agent = (IModulePlayerAgent)new Ay(NostalgicPlayerBootstrap.AgentWorkerFactory).CreateInstance(Guid.Empty);
        return agent.Identify(fileInfo) == AgentResult.Ok ? agent : null;
    }

    private static IModulePlayerAgent? CreateXmpAgent(string filePath)
    {
        using var loader = new SimpleLoader(filePath);
        using var stream = loader.OpenFile();
        var moduleStream = new ModuleStream(stream, false);
        var fileInfo = new PlayerFileInfo(filePath, moduleStream, loader);

        var libXmp = LibXmp.Xmp_Create_Context();
        var retVal = libXmp.Xmp_Test_Module_From_File(fileInfo.ModuleStream, out var testInfo);
        libXmp.Xmp_Free_Context();

        if (retVal != 0 || testInfo is null)
        {
            return null;
        }

        return new Xmp().CreateInstance(testInfo.Id) as IModulePlayerAgent;
    }

    private static IModulePlayerAgent? CreateModTrackerAgent(string filePath)
    {
        using var loader = new SimpleLoader(filePath);
        using var stream = loader.OpenFile();
        var moduleStream = new ModuleStream(stream, false);
        var fileInfo = new PlayerFileInfo(filePath, moduleStream, loader);

        var identifyInfo = ((IPlayerAgentMultipleFormatIdentify)new ModTracker()).IdentifyFormat(fileInfo);
        return identifyInfo?.Worker as IModulePlayerAgent;
    }

    private static IModulePlayerAgent? CreateSidAgent(string filePath)
    {
        using var loader = new SimpleLoader(filePath);
        using var stream = loader.OpenFile();
        var moduleStream = new ModuleStream(stream, false);
        var fileInfo = new PlayerFileInfo(filePath, moduleStream, loader);

        var agent = (IModulePlayerAgent)new SidPlay(NostalgicPlayerBootstrap.AgentWorkerFactory).CreateInstance(Guid.Empty);
        return agent.Identify(fileInfo) == AgentResult.Ok ? agent : null;
    }

    private static IModulePlayerAgent? CreateHivelyAgent(string filePath)
    {
        using var loader = new SimpleLoader(filePath);
        using var stream = loader.OpenFile();
        var moduleStream = new ModuleStream(stream, false);
        var fileInfo = new PlayerFileInfo(filePath, moduleStream, loader);

        var hively = new HivelyTracker();
        foreach (var info in hively.AgentInformation)
        {
            var worker = (IModulePlayerAgent)hively.CreateInstance(info.TypeId);
            if (worker.Identify(fileInfo) == AgentResult.Ok)
            {
                return worker;
            }
        }

        return null;
    }

    private static IModulePlayerAgent? CreateTfmxAgent(string filePath)
    {
        using var loader = new SimpleLoader(filePath);
        using var stream = loader.OpenFile();
        var moduleStream = new ModuleStream(stream, false);
        var fileInfo = new PlayerFileInfo(filePath, moduleStream, loader);

        var identifyInfo = ((IPlayerAgentMultipleFormatIdentify)new Tfmx()).IdentifyFormat(fileInfo);
        return identifyInfo?.Worker as IModulePlayerAgent;
    }
}