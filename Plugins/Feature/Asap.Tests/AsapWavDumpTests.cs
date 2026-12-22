// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using RetroFormats.Plugin.Engine;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Settings;
using Xunit.Abstractions;

namespace Asap.Tests;

// Renders every committed fixture to a .wav so the audio can actually be listened to (the one check the test
// harness can't make), and — when the full local SAP library is present — a spread of it too. Output lands in
// ~/Music/Sap-wav/. Mirrors AyWavDumpTests. Run:
//   dotnet test --filter AsapWavDumpTests -l "console;verbosity=detailed"
public sealed class AsapWavDumpTests(ITestOutputHelper output)
{
    private const string CorpusRoot = "/Users/damien/Music/Sap";
    private const int SampleRate = 44100;
    private const int Seconds = 20;

    static AsapWavDumpTests()
    {
        NostalgicPlayerBootstrap.Initialize(new RetroFormatsSettings());
    }

    [CorpusRequiredFact]
    public void Dump_fixtures_and_a_local_spread_to_wav()
    {
        var outDir = Path.Combine(Path.GetDirectoryName(CorpusRoot)!, "Sap-wav");
        Directory.CreateDirectory(outDir);

        // The committed fixtures always render; a few representative library tunes join in when the corpus is
        // present (mono, dual-POKEY stereo, multi-song, and a native RMT).
        var picks = Fixtures.All().ToList();
        if (Directory.Exists(CorpusRoot))
        {
            foreach (var rel in new[]
                     {
                         "Games/Web_Master.sap",
                         "Composers/Sterba_Radek/Toothed.sap",
                         "Games/Ballistic_Interceptor.sap",
                         "Misc/Chicken_Valley.rmt"
                     })
            {
                var abs = Path.Combine(CorpusRoot, rel);
                if (File.Exists(abs))
                {
                    picks.Add(abs);
                }
            }
        }
        else
        {
            output.WriteLine("local corpus absent — dumping committed fixtures only");
        }

        foreach (var path in picks)
        {
            try
            {
                var agent = new RetroAgentRegistry().CreateAgent(path);
                if (agent is null)
                {
                    output.WriteLine($"{Path.GetFileName(path)}: no agent claimed it");
                    continue;
                }

                using var provider = new RetroPcmProvider(agent, path, 0);
                provider.StartRendering();

                var pcm = new List<byte>(SampleRate * Seconds * 4);
                long nonZero = 0;
                var sw = Stopwatch.StartNew();

                while (sw.Elapsed < TimeSpan.FromSeconds(Seconds + 10) && pcm.Count < SampleRate * Seconds * 4)
                {
                    var (data, _) = provider.FillBuffer();
                    if (data.Length == 0)
                    {
                        Thread.Sleep(10);
                        continue;
                    }

                    pcm.AddRange(data);
                    for (var i = 0; i + 1 < data.Length; i += 2)
                    {
                        if ((short)(data[i] | data[i + 1] << 8) != 0)
                        {
                            nonZero++;
                        }
                    }
                }

                var wavName = Path.GetFileNameWithoutExtension(path) + ".wav";
                var wavPath = Path.Combine(outDir, wavName);
                WriteWav(wavPath, pcm.ToArray(), SampleRate);
                output.WriteLine($"{Path.GetFileName(path)}: nonZero={nonZero} -> {wavName}");
            }
            catch (Exception ex)
            {
                output.WriteLine($"{Path.GetFileName(path)}: FAILED {ex.GetType().Name}: {ex.Message}");
            }
        }

        output.WriteLine($"WAVs written to: {outDir}");
    }

    private static void WriteWav(string path, byte[] pcm, int sampleRate)
    {
        using var fs = new FileStream(path, FileMode.Create);
        using var w = new BinaryWriter(fs);
        const short channels = 2;
        const short bitsPerSample = 16;
        var byteRate = sampleRate * channels * bitsPerSample / 8;

        w.Write("RIFF"u8.ToArray());
        w.Write(36 + pcm.Length);
        w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray());
        w.Write(16);
        w.Write((short)1); // PCM
        w.Write(channels);
        w.Write(sampleRate);
        w.Write(byteRate);
        w.Write((short)(channels * bitsPerSample / 8));
        w.Write(bitsPerSample);
        w.Write("data"u8.ToArray());
        w.Write(pcm.Length);
        w.Write(pcm);
    }
}