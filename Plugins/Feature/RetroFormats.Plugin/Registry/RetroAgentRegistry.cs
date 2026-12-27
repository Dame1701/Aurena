// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Platforms;
using Polycode.NostalgicPlayer.Agent.Player.Actionamics;
using Polycode.NostalgicPlayer.Agent.Player.ActivisionPro;
using Polycode.NostalgicPlayer.Agent.Player.AmosMusicBank;
using Polycode.NostalgicPlayer.Agent.Player.ArtOfNoise;
using Polycode.NostalgicPlayer.Agent.Player.Asap;
using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Polycode.NostalgicPlayer.Agent.Player.BenDaglish;
using Polycode.NostalgicPlayer.Agent.Player.DavidWhittaker;
using Polycode.NostalgicPlayer.Agent.Player.DeltaMusic10;
using Polycode.NostalgicPlayer.Agent.Player.DeltaMusic20;
using Polycode.NostalgicPlayer.Agent.Player.DigiBooster;
using Polycode.NostalgicPlayer.Agent.Player.DigiBoosterPro;
using Polycode.NostalgicPlayer.Agent.Player.DigitalMugician;
using Polycode.NostalgicPlayer.Agent.Player.DigitalSoundStudio;
using Polycode.NostalgicPlayer.Agent.Player.FaceTheMusic;
using Polycode.NostalgicPlayer.Agent.Player.Fred;
using Polycode.NostalgicPlayer.Agent.Player.FutureComposer;
using Polycode.NostalgicPlayer.Agent.Player.GameMusicCreator;
using Polycode.NostalgicPlayer.Agent.Player.Hippel;
using Polycode.NostalgicPlayer.Agent.Player.HivelyTracker;
using Polycode.NostalgicPlayer.Agent.Player.IffSmus;
using Polycode.NostalgicPlayer.Agent.Player.JamCracker;
using Polycode.NostalgicPlayer.Agent.Player.Med;
using Polycode.NostalgicPlayer.Agent.Player.ModTracker;
using Polycode.NostalgicPlayer.Agent.Player.MusicAssembler;
using Polycode.NostalgicPlayer.Agent.Player.MusiclineEditor;
using Polycode.NostalgicPlayer.Agent.Player.OctaMed;
using Polycode.NostalgicPlayer.Agent.Player.Oktalyzer;
using Polycode.NostalgicPlayer.Agent.Player.OpenMpt;
using Polycode.NostalgicPlayer.Agent.Player.PumaTracker;
using Polycode.NostalgicPlayer.Agent.Player.QuadraComposer;
using Polycode.NostalgicPlayer.Agent.Player.RonKlaren;
using Polycode.NostalgicPlayer.Agent.Player.Sawteeth;
using Polycode.NostalgicPlayer.Agent.Player.SidMon10;
using Polycode.NostalgicPlayer.Agent.Player.SidMon20;
using Polycode.NostalgicPlayer.Agent.Player.SidPlay;
using Polycode.NostalgicPlayer.Agent.Player.SonicArranger;
using Polycode.NostalgicPlayer.Agent.Player.SoundControl;
using Polycode.NostalgicPlayer.Agent.Player.SoundFactory;
using Polycode.NostalgicPlayer.Agent.Player.SoundFx;
using Polycode.NostalgicPlayer.Agent.Player.SoundMon;
using Polycode.NostalgicPlayer.Agent.Player.Synthesis;
using Polycode.NostalgicPlayer.Agent.Player.Tfmx;
using Polycode.NostalgicPlayer.Agent.Player.VoodooSupremeSynthesizer;
using Polycode.NostalgicPlayer.Agent.Player.Xmp;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Interfaces.Agents;
using Polycode.NostalgicPlayer.Kit.Interfaces.Agents.Players;
using Polycode.NostalgicPlayer.Kit.Streams;
using RetroFormats.Plugin.Engine;
// Upstream quirk: the InStereo20 project's agent class is itself named InStereo10 (in the InStereo20
// namespace), so a plain `using` of both namespaces would make `InStereo10` ambiguous. Alias both.
using InStereo10Agent = Polycode.NostalgicPlayer.Agent.Player.InStereo10.InStereo10;
using InStereo20Agent = Polycode.NostalgicPlayer.Agent.Player.InStereo20.InStereo10;

namespace RetroFormats.Plugin.Registry;

// Maps a file extension to the NostalgicPlayer agent(s) that can play it, and to the machine the format
// targets. One extension can be claimed by several agents (".sid" by SidPlay and both SidMons; ".fc" by
// both ASAP and FutureComposer), so routing is by *candidate list*: at scan time each candidate's own
// Identify() is tried in registration order and the first that accepts the file wins. Extension alone is
// only the filter that decides which files are worth opening — the file's content decides the agent.
internal sealed class RetroAgentRegistry
{

    private readonly Dictionary<string, List<Candidate>> byExtension = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ComputerPlatform> platformByExtension = new(StringComparer.OrdinalIgnoreCase);

    public RetroAgentRegistry()
    {
        // Multi-format tracker engines. Xmp's formats span PC and Amiga, so it asserts no single machine;
        // the others are Amiga. Registered first so the general engines are tried ahead of the format-specific
        // replayers on any shared extension (e.g. ".mod", claimed by both Xmp and ModTracker).
        RegisterEager(new Xmp(), ComputerPlatform.Unknown);

        // Xmp deliberately refuses modules made with ModPlug Tracker / OpenMPT and leaves them to OpenMpt, so it
        // follows Xmp: every module Xmp still plays stays with Xmp, and only the ones it hands off reach OpenMpt
        // (rather than falling through to ModTracker, or to nothing for ".xm"/".it").
        RegisterEager(new OpenMpt(), ComputerPlatform.Unknown);
        RegisterEager(new ModTracker(), ComputerPlatform.Amiga);
        RegisterEager(new Tfmx(), ComputerPlatform.Amiga);
        RegisterEager(new OctaMed(), ComputerPlatform.Amiga);
        RegisterEager(new SoundControl(), ComputerPlatform.Amiga);

        // C64. SidPlay is the standard PSID/RSID player and is tried before the two SidMon replayers, which
        // also claim ".sid". SidPlay is factory-bound, so it is built lazily (see RegisterLazy).
        RegisterLazy(f => new SidPlay(f), ["sid", "c64", "mus", "str", "prg"], ComputerPlatform.C64);
        RegisterEager(new SidMon10(), ComputerPlatform.C64);
        RegisterEager(new SidMon20(), ComputerPlatform.C64);

        // Amiga custom replayers and trackers.
        RegisterEager(new HivelyTracker(), ComputerPlatform.Amiga);
        RegisterEager(new DavidWhittaker(), ComputerPlatform.Amiga);
        RegisterEager(new BenDaglish(), ComputerPlatform.Amiga);
        RegisterEager(new Fred(), ComputerPlatform.Amiga);
        RegisterEager(new FutureComposer(), ComputerPlatform.Amiga);
        RegisterEager(new Hippel(), ComputerPlatform.Amiga);
        RegisterEager(new SoundMon(), ComputerPlatform.Amiga);
        RegisterEager(new SonicArranger(), ComputerPlatform.Amiga);
        RegisterEager(new DeltaMusic10(), ComputerPlatform.Amiga);
        RegisterEager(new DeltaMusic20(), ComputerPlatform.Amiga);
        RegisterEager(new DigiBooster(), ComputerPlatform.Amiga);
        RegisterEager(new DigiBoosterPro(), ComputerPlatform.Amiga);
        RegisterEager(new DigitalMugician(), ComputerPlatform.Amiga);
        RegisterEager(new DigitalSoundStudio(), ComputerPlatform.Amiga);
        RegisterEager(new Actionamics(), ComputerPlatform.Amiga);
        RegisterEager(new ActivisionPro(), ComputerPlatform.Amiga);
        RegisterEager(new AmosMusicBank(), ComputerPlatform.Amiga);
        RegisterEager(new ArtOfNoise(), ComputerPlatform.Amiga);
        RegisterEager(new FaceTheMusic(), ComputerPlatform.Amiga);
        RegisterEager(new GameMusicCreator(), ComputerPlatform.Amiga);
        RegisterEager(new IffSmus(), ComputerPlatform.Amiga);
        RegisterEager(new InStereo10Agent(), ComputerPlatform.Amiga);
        RegisterEager(new InStereo20Agent(), ComputerPlatform.Amiga);
        RegisterEager(new JamCracker(), ComputerPlatform.Amiga);
        RegisterEager(new Med(), ComputerPlatform.Amiga);
        RegisterEager(new MusicAssembler(), ComputerPlatform.Amiga);
        RegisterEager(new MusiclineEditor(), ComputerPlatform.Amiga);
        RegisterEager(new Oktalyzer(), ComputerPlatform.Amiga);
        RegisterEager(new PumaTracker(), ComputerPlatform.Amiga);
        RegisterEager(new QuadraComposer(), ComputerPlatform.Amiga);
        RegisterEager(new RonKlaren(), ComputerPlatform.Amiga);
        RegisterEager(new SoundFactory(), ComputerPlatform.Amiga);
        RegisterEager(new SoundFx(), ComputerPlatform.Amiga);
        RegisterEager(new Synthesis(), ComputerPlatform.Amiga);
        RegisterEager(new VoodooSupremeSynthesizer(), ComputerPlatform.Amiga);

        // Cross-platform softsynth — asserts no single machine.
        RegisterEager(new Sawteeth(), ComputerPlatform.Unknown);

        // Atari 8-bit POKEY (ASAP) and Spectrum/Amstrad (AY). Both are factory-bound and self-contained
        // agents whose extensions are content-identified, so they carry an explicit extension list. ASAP is
        // the Atari 8-bit, so it stamps the Atari 800; ".ay" is Spectrum-vs-CPC only in the replay code, so
        // it defers its machine (Unknown) — the scanner resolves ".ay" via AyMachineDetector.
        RegisterLazy(f => new Asap(f),
            ["sap", "cmc", "cm3", "cmr", "cms", "dmc", "dlt", "mpt", "mpd", "rmt", "tmc", "tm8", "tm2", "fc"],
            ComputerPlatform.Atari800);
        RegisterLazy(f => new Ay(f), ["ay"], ComputerPlatform.Unknown);

        // ".psg" is a dump of the AY register writes themselves, so there is no replay code to detect a
        // machine from — a dump says which machine it came off only if its writer stamped the marker the
        // scanner reads (PsgMachineDetector), and today that means the Amstrad. This is the fallback for
        // the unmarked ones: the Spectrum, whose clock is also what an unmarked dump plays at, so badge and
        // pitch agree.
        RegisterLazy(f => new Psg(f), ["psg"], ComputerPlatform.ZxSpectrum);

        Extensions = new HashSet<string>(byExtension.Keys, StringComparer.OrdinalIgnoreCase);
    }

    // The retro file extensions, exposed as the scan coordinator's file-type filter and as the set of
    // formats the retro media engine advertises it can decode.
    public IReadOnlySet<string> Extensions { get; }

    // The machine a file targets, derived purely from its extension. Where an extension is shared across
    // machines a concrete machine wins over Unknown (see RegisterExtension); a format that spans machines
    // (Xmp's trackers, ".ay", ASAP) resolves to Unknown, and the scanner refines ".ay" at scan time.
    public ComputerPlatform PlatformForExtension(string filePath)
    {
        var ext = Path.GetExtension(filePath).TrimStart('.').ToLowerInvariant();
        return platformByExtension.GetValueOrDefault(ext, ComputerPlatform.Unknown);
    }

    // Returns a loaded-capable agent for the file, or null when no registered agent recognises it. Tries
    // each candidate for the extension in registration order and returns the first whose Identify accepts
    // the file, so extensions shared by several formats resolve by content.
    public IModulePlayerAgent? CreateAgent(string filePath)
    {
        var ext = Path.GetExtension(filePath).TrimStart('.').ToLowerInvariant();
        if (!byExtension.TryGetValue(ext, out var candidates))
        {
            return null;
        }

        foreach (var candidate in candidates)
        {
            var agent = Identify(candidate, filePath);
            if (agent is not null)
            {
                return agent;
            }
        }

        return null;
    }

    // Registers a parameterless agent by asking it (or its per-format workers) which extensions it plays.
    // Multi-format agents expose their extensions directly and identify via IdentifyFormat; simple agents
    // carry their extensions on the worker, so one worker per AgentInformation entry is created to read them.
    private void RegisterEager(IAgent agent, ComputerPlatform platform)
    {
        if (agent is IPlayerAgentMultipleFormatIdentify multi)
        {
            foreach (var ext in multi.FileExtensions)
            {
                RegisterExtension(ext, new Candidate(() => agent, true, Guid.Empty), platform);
            }

            return;
        }

        foreach (var info in agent.AgentInformation)
        {
            if (agent.CreateInstance(info.TypeId) is not IPlayerAgent worker)
            {
                continue;
            }

            var typeId = info.TypeId;
            foreach (var ext in worker.FileExtensions)
            {
                RegisterExtension(ext, new Candidate(() => agent, false, typeId), platform);
            }
        }
    }

    // Registers a factory-bound agent (SidPlay/Ay/Asap) against an explicit extension list. The agent is
    // built lazily on first use because its worker factory isn't available until NostalgicPlayerBootstrap
    // has initialised; the explicit list means enumerating Extensions never forces that construction.
    private void RegisterLazy(Func<IAgentWorkerFactory, IAgent> build, string[] extensions,
        ComputerPlatform platform)
    {
        var lazy = new Lazy<IAgent>(() => build(NostalgicPlayerBootstrap.AgentWorkerFactory));
        foreach (var ext in extensions)
        {
            RegisterExtension(ext, new Candidate(() => lazy.Value, false, Guid.Empty), platform);
        }
    }

    private void RegisterExtension(string ext, Candidate candidate, ComputerPlatform platform)
    {
        if (!byExtension.TryGetValue(ext, out var candidates))
        {
            byExtension[ext] = candidates = [];
        }

        candidates.Add(candidate);

        // A concrete machine wins over Unknown, and the first concrete claim wins any tie — so ".mod"
        // (Xmp=Unknown, ModTracker=Amiga) resolves to Amiga while ".sid" stays C64 across all three players.
        if (!platformByExtension.TryGetValue(ext, out var existing) || existing == ComputerPlatform.Unknown)
        {
            platformByExtension[ext] = platform;
        }
    }

    private static IModulePlayerAgent? Identify(Candidate candidate, string filePath)
    {
        using var loader = new SimpleLoader(filePath);
        using var stream = loader.OpenFile();
        var moduleStream = new ModuleStream(stream, false);
        var fileInfo = new PlayerFileInfo(filePath, moduleStream, loader);

        var agent = candidate.GetAgent();
        if (candidate.MultiFormat)
        {
            return ((IPlayerAgentMultipleFormatIdentify)agent).IdentifyFormat(fileInfo)?.Worker
                as IModulePlayerAgent;
        }

        return agent.CreateInstance(candidate.TypeId) is IModulePlayerAgent worker &&
               worker.Identify(fileInfo) == AgentResult.Ok
            ? worker
            : null;
    }

    // A single agent that can service an extension. Multi-format agents (Xmp/ModTracker/Tfmx/OctaMed/
    // SoundControl) hand back the correct worker from IdentifyFormat; simple agents create a worker for
    // TypeId and answer via the worker's own Identify. GetAgent is deferred so the factory-bound agents
    // (SidPlay/Ay/Asap) are only constructed once NostalgicPlayerBootstrap has been initialised.
    private readonly record struct Candidate(Func<IAgent> GetAgent, bool MultiFormat, Guid TypeId);
}