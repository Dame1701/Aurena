// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Xunit.Abstractions;

namespace Ay.Tests;

// Renders a few representative .ay files to .wav so the audio can actually be listened to (the one check the
// test harness can't make). Output lands in ~/Music/Retro/ay-spike-wav/. Run:
//   dotnet test --filter AyWavDumpTests -l "console;verbosity=detailed"
public sealed class AyWavDumpTests(ITestOutputHelper output)
{
    private const string CorpusRoot = "/Users/damien/Music/AY";
    private const int SampleRate = 44100;
    private const int Seconds = 20;

    [CorpusRequiredFact]
    public void Dump_representative_files_to_wav()
    {
        if (!Directory.Exists(CorpusRoot))
        {
            output.WriteLine("corpus absent — skipping");
            return;
        }

        var outDir = Path.Combine(Path.GetDirectoryName(CorpusRoot)!, "ay-spike-wav");
        Directory.CreateDirectory(outDir);

        // A spread across both machines and the interrupt-model split, plus the previously-crashing file.
        string[] picks =
        [
            "Spectrum/Demos/X-agon_of_Phantasy-FA-Digitune1.ay", // AY-as-DAC digitune (sample-accurate path)
            "Spectrum/Games/Athena.AY", // beeper
            "Spectrum/Games/Arkanoid.AY", // beeper
            "Spectrum/Games/AndyCapp.ay", // AY (regression check)
            "Spectrum/Demos/2BY_OLEG.ay", // AY (regression check)
            "CPC/Games/Burnin'Rubber.ay" // CPC AY (regression check)
        ];

        foreach (var rel in picks)
        {
            var path = Path.Combine(CorpusRoot, rel);
            if (!File.Exists(path))
            {
                output.WriteLine($"missing {rel}");
                continue;
            }

            try
            {
                var module = AyModuleLoader.Load(File.ReadAllBytes(path));
                using var driver = new AyReplayDriver(module.Songs[module.FirstSong], SampleRate);

                var pcm = new List<byte>(SampleRate * Seconds * 4);
                var left = new short[SampleRate];
                var right = new short[SampleRate];
                long nonZero = 0;

                for (var frame = 0; frame < 50 * Seconds; frame++)
                {
                    var count = driver.RenderFrame(left, right);
                    for (var i = 0; i < count; i++)
                    {
                        if (left[i] != 0 || right[i] != 0)
                        {
                            nonZero++;
                        }

                        pcm.Add((byte)(left[i] & 0xFF));
                        pcm.Add((byte)(left[i] >> 8 & 0xFF));
                        pcm.Add((byte)(right[i] & 0xFF));
                        pcm.Add((byte)(right[i] >> 8 & 0xFF));
                    }
                }

                var wavName = rel.Replace('/', '_').Replace(".AY", "").Replace(".ay", "") + ".wav";
                var wavPath = Path.Combine(outDir, wavName);
                WriteWav(wavPath, pcm.ToArray(), SampleRate);
                output.WriteLine($"{rel}: machine={driver.DetectedMachine} nonZero={nonZero} faulted={driver.Faulted} -> {wavName}");
            }
            catch (Exception ex)
            {
                output.WriteLine($"{rel}: FAILED {ex.GetType().Name}: {ex.Message}");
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